using MessagePack;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;
using System.Buffers;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;

namespace CommonNetFuncs.Web.Requests.MessagePack;

/// <summary>
/// Streams IAsyncEnumerable data with content negotiation support (MessagePack or JSON).
/// Supports MessagePack binary streaming and newline-delimited JSON (NDJSON) streaming based on the Accept header.
/// Each item is serialized individually and written to the stream for memory-efficient streaming.
/// </summary>
/// <typeparam name="T">Type of items to stream</typeparam>
/// <param name="data">The async enumerable data to stream</param>
/// <param name="messagePackOptions">
/// Optional MessagePack serializer options. When omitted, registered MVC MessagePack output formatter options are used when available;
/// otherwise <see cref="MessagePackSerializerOptions.Default"/> is used.
/// </param>
/// <param name="jsonOptions">Optional JSON serializer options</param>
/// <param name="successStatusCode">Status code to return when data is present (default: 200 OK)</param>
/// <param name="emptyStatusCode">Status code to return when no data is present (default: 204 No Content)</param>
/// <remarks>
/// Creates a new MessagePackStreamingResult with content negotiation.
/// Supports: application/json (NDJSON), application/x-msgpack, and */* (defaults to JSON).
/// Returns 400 Bad Request for unsupported Accept headers.
/// </remarks>
public class MessagePackStreamingResult<T>(
	IAsyncEnumerable<T> data,
	MessagePackSerializerOptions? messagePackOptions = null,
	JsonSerializerOptions? jsonOptions = null,
	int successStatusCode = StatusCodes.Status200OK,
	int emptyStatusCode = StatusCodes.Status204NoContent) : IActionResult, IResult
{
	private static readonly byte[] NewLine = [(byte)'\n'];

	private readonly IAsyncEnumerable<T> data = data ?? throw new ArgumentNullException(nameof(data));
	private readonly MessagePackSerializerOptions? messagePackOptions = messagePackOptions;
	private readonly JsonSerializerOptions? jsonOptions = jsonOptions;
	private readonly int successStatusCode = successStatusCode;
	private readonly int emptyStatusCode = emptyStatusCode;

	public async Task ExecuteResultAsync(ActionContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		await ExecuteAsync(context.HttpContext).ConfigureAwait(false);
	}

	public async Task ExecuteAsync(HttpContext httpContext)
	{
		ArgumentNullException.ThrowIfNull(httpContext);

		HttpRequest request = httpContext.Request;
		HttpResponse response = httpContext.Response;
		CancellationToken cancellationToken = httpContext.RequestAborted;

		// Content negotiation: determine format from Accept header
		StringValues acceptHeader = request.Headers[HeaderNames.Accept];
		StreamingFormat format = DetermineFormat(acceptHeader);

		if (format == StreamingFormat.Unsupported)
		{
			response.StatusCode = StatusCodes.Status400BadRequest;
			response.ContentType = "text/plain";
			await response.WriteAsync($"Unsupported Accept header: {acceptHeader}. Supported formats: application/json, application/x-msgpack", cancellationToken).ConfigureAwait(false);
			return;
		}

		// Set content type based on negotiated format
		response.ContentType = format == StreamingFormat.MessagePack ? "application/x-msgpack" : "application/x-ndjson";
		response.StatusCode = successStatusCode;

		bool hasData = false;
		MessagePackSerializerOptions resolvedMessagePackOptions = messagePackOptions ??
			(format == StreamingFormat.MessagePack ? GetMvcMessagePackOptions(httpContext) : null) ??
			MessagePackSerializerOptions.Default;

		// One serialization buffer per response (never shared between concurrent executions), reused for every MessagePack item
		ArrayBufferWriter<byte>? messagePackBuffer = null;

		try
		{
			await foreach (T item in data.WithCancellation(cancellationToken).ConfigureAwait(false))
			{
				hasData = true;

				if (format == StreamingFormat.MessagePack)
				{
					messagePackBuffer ??= new ArrayBufferWriter<byte>();
					await WriteMessagePackItemAsync(response, messagePackBuffer, item, resolvedMessagePackOptions, cancellationToken).ConfigureAwait(false);
				}
				else // JSON
				{
					await WriteJsonItemAsync(response, item, cancellationToken).ConfigureAwait(false);
				}
			}

			if (!hasData && !response.HasStarted)
			{
				response.StatusCode = emptyStatusCode;
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// Client disconnected or request was aborted; not a server error.
			if (!response.HasStarted)
			{
				response.StatusCode = StatusCodes.Status499ClientClosedRequest; // Non-standard status code for client closed request
			}
		}
		catch (Exception)
		{
			if (!response.HasStarted)
			{
				response.StatusCode = StatusCodes.Status500InternalServerError;
			}
			throw;
		}
	}

	private static StreamingFormat DetermineFormat(StringValues acceptHeader)
	{
		bool hasHeader = false;
		bool acceptsJson = false;
		for (int i = 0; i < acceptHeader.Count; i++)
		{
			string? value = acceptHeader[i];
			if (string.IsNullOrWhiteSpace(value))
			{
				continue;
			}

			hasHeader = true;
			if (value.Contains("application/x-msgpack", StringComparison.OrdinalIgnoreCase) ||
				value.Contains("application/msgpack", StringComparison.OrdinalIgnoreCase))
			{
				return StreamingFormat.MessagePack;
			}

			acceptsJson |= value.Contains("application/json", StringComparison.OrdinalIgnoreCase) ||
				value.Contains("application/x-ndjson", StringComparison.OrdinalIgnoreCase) ||
				value.Contains("*/*", StringComparison.OrdinalIgnoreCase) ||
				value.Contains("application/*", StringComparison.OrdinalIgnoreCase);
		}

		if (!hasHeader || acceptsJson)
		{
			return StreamingFormat.Json;
		}

		// Unsupported format
		return StreamingFormat.Unsupported;
	}

	private static MessagePackSerializerOptions? GetMvcMessagePackOptions(HttpContext httpContext)
	{
		IServiceProvidersFeature? serviceProviders = httpContext.Features.Get<IServiceProvidersFeature>();
		if (serviceProviders?.RequestServices is not { } requestServices || requestServices.GetService(typeof(IOptions<MvcOptions>)) is not IOptions<MvcOptions> mvcOptions)
		{
			return null;
		}

		IOutputFormatter? formatter = mvcOptions.Value.OutputFormatters.FirstOrDefault(static formatter => formatter is OutputFormatter outputFormatter &&
			outputFormatter.SupportedMediaTypes.Any(static mediaType => mediaType.Equals("application/x-msgpack", StringComparison.OrdinalIgnoreCase)));

		if (formatter is null)
		{
			return null;
		}

		return MessagePackStreamingFormatterOptions.Get(formatter);
	}

	private static async Task WriteMessagePackItemAsync(HttpResponse response, ArrayBufferWriter<byte> bufferWriter, T item,
		MessagePackSerializerOptions serializerOptions, CancellationToken cancellationToken)
	{
		bufferWriter.ResetWrittenCount();
		MessagePackSerializer.Serialize(bufferWriter, item, serializerOptions);

		await response.Body.WriteAsync(bufferWriter.WrittenMemory, cancellationToken).ConfigureAwait(false);
		await response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	private async Task WriteJsonItemAsync(HttpResponse response, T item, CancellationToken cancellationToken)
	{
		// Serialize item as JSON
		byte[] jsonBytes = JsonSerializer.SerializeToUtf8Bytes(item, jsonOptions);

		// Write JSON followed by newline (NDJSON format)
		await response.Body.WriteAsync(jsonBytes, cancellationToken).ConfigureAwait(false);
		await response.Body.WriteAsync(NewLine, cancellationToken).ConfigureAwait(false);
		await response.Body.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	private enum StreamingFormat
	{
		Json,
		MessagePack,
		Unsupported
	}
}

internal static class MessagePackStreamingFormatterOptions
{
	private static readonly ConcurrentDictionary<Type, FormatterOptionsAccessor> Accessors = new();

	internal static MessagePackSerializerOptions? Get(IOutputFormatter formatter)
	{
		FormatterOptionsAccessor accessor = Accessors.GetOrAdd(formatter.GetType(),
			static type => new FormatterOptionsAccessor(type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
				.FirstOrDefault(static field => field.FieldType == typeof(MessagePackSerializerOptions))));

		return accessor.Field?.GetValue(formatter) as MessagePackSerializerOptions;
	}

	private sealed class FormatterOptionsAccessor(FieldInfo? field)
	{
		internal FieldInfo? Field { get; } = field;
	}
}
