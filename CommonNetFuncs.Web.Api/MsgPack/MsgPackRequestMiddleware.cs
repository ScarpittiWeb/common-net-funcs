using MessagePack;
using Microsoft.AspNetCore.Http;

namespace CommonNetFuncs.Web.Api.MsgPack;

/// <summary>
/// Converts a MsgPack-encoded request body to JSON so that the standard
/// <c>[FromBody]</c> parameter binding can deserialise it.  Must be inserted into the
/// pipeline <em>before routing</em>.
/// </summary>
public sealed class MsgPackRequestMiddleware(RequestDelegate next, MessagePackSerializerOptions? options = null)
{
	private const string MsgPackMime = "application/x-msgpack";
	private readonly MessagePackSerializerOptions options = options ?? MessagePackSerializerOptions.Default;

	public Task InvokeAsync(HttpContext context)
	{
		string contentType = context.Request.ContentType ?? string.Empty;
		return contentType.Contains(MsgPackMime, StringComparison.OrdinalIgnoreCase) ? TransformThenContinueAsync(context) : next(context);
	}

	private async Task TransformThenContinueAsync(HttpContext context)
	{
		await TransformRequestBodyAsync(context, options).ConfigureAwait(false);
		await next(context).ConfigureAwait(false);
	}

	private static async Task TransformRequestBodyAsync(HttpContext context, MessagePackSerializerOptions options)
	{
		// Pre-size with the declared Content-Length to avoid internal resizing.
		// Plain `using` is correct: MemoryStream does not override DisposeAsync(), so
		// `await using` would create a needless async state-machine transition.
		using MemoryStream ms = new((int)(context.Request.ContentLength ?? 4096));
		await context.Request.Body.CopyToAsync(ms, context.RequestAborted).ConfigureAwait(false);

		int written = (int)ms.Length;
		if (written == 0)
		{
			return;
		}

		// Deserialize through the configured options so whole-message processors such as LZ4
		// are applied before the untyped MessagePack value is converted to JSON.
		object? value = MessagePackSerializer.Deserialize<object>(ms.GetBuffer().AsSpan(0, written), options);
		byte[] jsonBytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(value);

		context.Request.Body = new MemoryStream(jsonBytes, writable: false);
		context.Request.ContentType = "application/json; charset=utf-8";
		context.Request.ContentLength = jsonBytes.Length;
	}
}