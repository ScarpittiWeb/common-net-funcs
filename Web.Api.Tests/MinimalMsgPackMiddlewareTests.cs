using CommonNetFuncs.Web.Api.MsgPack;
using MessagePack;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using static Xunit.TestContext;

namespace Web.Api.Tests;

[MessagePackObject]
public sealed class TestPayload
{
	[Key(0)]
	public string Name { get; set; } = string.Empty;
}

// ---------------------------------------------------------------------------
// MsgPackRequestMiddleware
// ---------------------------------------------------------------------------

public sealed class MsgPackRequestMiddlewareTests
{
	private const string MsgPackMimeType = "application/x-msgpack";
	private const string JsonMimeType = "application/json";

	private static async Task<(HttpClient Client, WebApplication App)> CreateMiddlewareApp(RequestDelegate handler, MessagePackSerializerOptions? options = null)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();
		builder.WebHost.UseTestServer();
		WebApplication app = builder.Build();
		app.UseMsgPackRequestBody(options);
		app.Run(handler);
		await app.StartAsync();
		return (app.GetTestClient(), app);
	}

	[Fact]
	public async Task InvokeAsync_NullContentType_CallsNextDirectly()
	{
		// GET request has no Content-Type → not msgpack → next called directly

		string capturedContentType = "NOT_SET";
		(HttpClient client, WebApplication app) = await CreateMiddlewareApp(async ctx =>
		{
			capturedContentType = ctx.Request.ContentType ?? string.Empty;
			ctx.Response.StatusCode = 200;
			await ctx.Response.CompleteAsync();
		});
		await using WebApplication _ = app;

		using HttpResponseMessage response = await client.GetAsync("/", Current.CancellationToken);

		capturedContentType.ShouldNotContain(MsgPackMimeType);
	}

	[Fact]
	public async Task InvokeAsync_NonMsgPackContentType_CallsNextDirectly()
	{
		// Non-msgpack Content-Type → next called directly, body/ContentType unchanged

		string capturedContentType = string.Empty;
		(HttpClient client, WebApplication app) = await CreateMiddlewareApp(async ctx =>
		{
			capturedContentType = ctx.Request.ContentType ?? string.Empty;
			ctx.Response.StatusCode = 200;
			await ctx.Response.CompleteAsync();
		});
		await using WebApplication _ = app;

		using HttpRequestMessage request = new(HttpMethod.Post, "/");
		request.Content = new StringContent("""{"data":"test"}""", Encoding.UTF8, JsonMimeType);
		await client.SendAsync(request, Current.CancellationToken);

		capturedContentType.ShouldContain(JsonMimeType);
		capturedContentType.ShouldNotContain(MsgPackMimeType);
	}

	[Fact]
	public async Task InvokeAsync_MsgPackContentType_EmptyBody_ContentTypeUnchanged()
	{
		// MsgPack Content-Type but zero-length body → second early return, ContentType stays msgpack

		string capturedContentType = string.Empty;
		(HttpClient client, WebApplication app) = await CreateMiddlewareApp(async ctx =>
		{
			capturedContentType = ctx.Request.ContentType ?? string.Empty;
			ctx.Response.StatusCode = 200;
			await ctx.Response.CompleteAsync();
		});
		await using WebApplication _ = app;

		using HttpRequestMessage request = new(HttpMethod.Post, "/");
		ByteArrayContent emptyContent = new([]);
		emptyContent.Headers.ContentType = new MediaTypeHeaderValue(MsgPackMimeType);
		request.Content = emptyContent;
		await client.SendAsync(request, Current.CancellationToken);

		capturedContentType.ShouldContain(MsgPackMimeType);
	}

	[Fact]
	public async Task InvokeAsync_MsgPackContentType_ValidBody_ConvertsBodyToJson()
	{
		// MsgPack Content-Type with valid body → body converted to JSON, ContentType set to JSON

		string capturedContentType = string.Empty;
		string capturedBody = string.Empty;
		(HttpClient client, WebApplication app) = await CreateMiddlewareApp(async ctx =>
		{
			capturedContentType = ctx.Request.ContentType ?? string.Empty;
			using StreamReader reader = new(ctx.Request.Body, Encoding.UTF8);
			capturedBody = await reader.ReadToEndAsync();
			ctx.Response.StatusCode = 200;
			await ctx.Response.CompleteAsync();
		});
		await using WebApplication _ = app;

		byte[] msgPackBytes = MessagePackSerializer.ConvertFromJson("""{"name":"msgpack"}""");
		using HttpRequestMessage request = new(HttpMethod.Post, "/");
		ByteArrayContent content = new(msgPackBytes);
		content.Headers.ContentType = new MediaTypeHeaderValue(MsgPackMimeType);
		request.Content = content;
		await client.SendAsync(request, Current.CancellationToken);

		capturedContentType.ShouldContain(JsonMimeType);
		capturedBody.ShouldContain("msgpack");
	}

	[Fact]
	public async Task InvokeAsync_LargeMsgPackBody_UsesJsonConversionWithoutTruncation()
	{
		string capturedBody = string.Empty;
		(HttpClient client, WebApplication app) = await CreateMiddlewareApp(async ctx =>
		{
			using StreamReader reader = new(ctx.Request.Body, Encoding.UTF8);
			capturedBody = await reader.ReadToEndAsync(Current.CancellationToken);
			ctx.Response.StatusCode = 200;
			await ctx.Response.CompleteAsync();
		});
		await using WebApplication _ = app;

		string expected = new('x', 100_000);
		byte[] msgPackBytes = MessagePackSerializer.Serialize(expected);
		using HttpRequestMessage request = new(HttpMethod.Post, "/");
		ByteArrayContent content = new(msgPackBytes);
		content.Headers.ContentType = new MediaTypeHeaderValue(MsgPackMimeType);
		request.Content = content;

		using HttpResponseMessage response = await client.SendAsync(request, Current.CancellationToken);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		capturedBody.ShouldBe(JsonSerializer.Serialize(expected));
	}

	[Fact]
	public async Task UseMsgPackRequestBody_ExtensionMethod_RegistersMiddleware()
	{
		// Extension method correctly registers MsgPackRequestMiddleware in the pipeline

		string capturedContentType = string.Empty;
		string capturedBody = string.Empty;
		(HttpClient client, WebApplication app) = await CreateMiddlewareApp(async ctx =>
		{
			capturedContentType = ctx.Request.ContentType ?? string.Empty;
			using StreamReader reader = new(ctx.Request.Body, Encoding.UTF8);
			capturedBody = await reader.ReadToEndAsync();
			ctx.Response.StatusCode = 200;
			await ctx.Response.CompleteAsync();
		});
		await using WebApplication _ = app;

		byte[] msgPackBytes = MessagePackSerializer.ConvertFromJson("""{"name":"registered"}""");
		using HttpRequestMessage request = new(HttpMethod.Post, "/");
		ByteArrayContent content = new(msgPackBytes);
		content.Headers.ContentType = new MediaTypeHeaderValue(MsgPackMimeType);
		request.Content = content;
		await client.SendAsync(request, Current.CancellationToken);

		capturedContentType.ShouldContain(JsonMimeType);
		capturedBody.ShouldContain("registered");
	}

	[Fact]
	public async Task UseMsgPackRequestBody_WithCustomOptions_UsesThoseOptionsForDecoding()
	{
		// Custom LZ4-compressed options → a payload compressed with Lz4Block is correctly decoded to JSON

		MessagePackSerializerOptions lz4Options = MessagePackSerializerOptions.Default.WithLz4Block();
		string capturedBody = string.Empty;
		(HttpClient client, WebApplication app) = await CreateMiddlewareApp(async ctx =>
		{
			using StreamReader reader = new(ctx.Request.Body, Encoding.UTF8);
			capturedBody = await reader.ReadToEndAsync();
			ctx.Response.StatusCode = 200;
			await ctx.Response.CompleteAsync();
		}, lz4Options);
		await using WebApplication _ = app;

		// Serialize with LZ4 options so the bytes on the wire are LZ4-compressed msgpack

		byte[] lz4Bytes = MessagePackSerializer.Serialize(new TestPayload { Name = "lz4payload" }, lz4Options);
		using HttpRequestMessage request = new(HttpMethod.Post, "/");
		ByteArrayContent content = new(lz4Bytes);
		content.Headers.ContentType = new MediaTypeHeaderValue(MsgPackMimeType);
		request.Content = content;
		await client.SendAsync(request, Current.CancellationToken);

		// The middleware must have used the LZ4 options to decompress and convert the body

		capturedBody.ShouldContain("lz4payload");
	}

	[Fact]
	public async Task UseMsgPackRequestBody_NullOptions_FallsBackToStandardOptions()
	{
		// Passing null → MessagePackSerializerOptions.Default is used; a standard-encoded payload converts correctly

		string capturedBody = string.Empty;
		(HttpClient client, WebApplication app) = await CreateMiddlewareApp(async ctx =>
		{
			using StreamReader reader = new(ctx.Request.Body, Encoding.UTF8);
			capturedBody = await reader.ReadToEndAsync();
			ctx.Response.StatusCode = 200;
			await ctx.Response.CompleteAsync();
		}, null);
		await using WebApplication _ = app;

		byte[] standardBytes = MessagePackSerializer.Serialize(new TestPayload { Name = "StandardFallback" });
		using HttpRequestMessage request = new(HttpMethod.Post, "/");
		ByteArrayContent content = new(standardBytes);
		content.Headers.ContentType = new MediaTypeHeaderValue(MsgPackMimeType);
		request.Content = content;
		await client.SendAsync(request, Current.CancellationToken);

		capturedBody.ShouldContain("StandardFallback");
	}
}

// ---------------------------------------------------------------------------
// MsgPackOutputFilter
// ---------------------------------------------------------------------------


public sealed class MsgPackOutputFilterTests
{
	private const string MsgPackMimeType = "application/x-msgpack";
	private const string JsonMimeType = "application/json";

	private static async Task<WebApplication> BuildRouteApp(Action<WebApplication> configure)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();
		builder.WebHost.UseTestServer();
		builder.Services.AddRouting();
		WebApplication app = builder.Build();
		app.UseRouting();
		configure(app);
		await app.StartAsync();
		return app;
	}

	[Fact]
	public async Task InvokeAsync_NoMsgPackAccept_ReturnsResultUnchanged()
	{
		// Client does not send Accept: application/x-msgpack → filter returns result unchanged (JSON)

		WebApplication app = await BuildRouteApp(static a => a.MapGet("/", static () => Results.Ok(new TestPayload { Name = "test" })).WithMsgPackOutput());
		await using WebApplication _ = app;

		using HttpClient client = app.GetTestClient();
		using HttpRequestMessage request = new(HttpMethod.Get, "/");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMimeType));
		using HttpResponseMessage response = await client.SendAsync(request, Current.CancellationToken);

		response.IsSuccessStatusCode.ShouldBeTrue();
		response.Content.Headers.ContentType?.MediaType.ShouldBe(JsonMimeType);
	}

	[Fact]
	public async Task InvokeAsync_MsgPackAccept_NonValueResult_PassesThroughUnchanged()
	{
		// Result is not IValueHttpResult (NoContent) → filter skips conversion, 204 returned

		WebApplication app = await BuildRouteApp(static a => a.MapGet("/", static () => Results.NoContent()).WithMsgPackOutput());
		await using WebApplication _ = app;

		using HttpClient client = app.GetTestClient();
		using HttpRequestMessage request = new(HttpMethod.Get, "/");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MsgPackMimeType));
		using HttpResponseMessage response = await client.SendAsync(request, Current.CancellationToken);

		response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
	}

	[Fact]
	public async Task InvokeAsync_MsgPackAccept_ProblemDetailResult_PassesThroughUnchanged()
	{
		// Result has ContentType: application/problem+json → filter skips conversion

		WebApplication app = await BuildRouteApp(static a => a.MapGet("/", static () => Results.Problem("error")).WithMsgPackOutput());
		await using WebApplication _ = app;

		using HttpClient client = app.GetTestClient();
		using HttpRequestMessage request = new(HttpMethod.Get, "/");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MsgPackMimeType));
		using HttpResponseMessage response = await client.SendAsync(request, Current.CancellationToken);

		response.Content.Headers.ContentType?.MediaType.ShouldNotBe(MsgPackMimeType);
	}

	[Fact]
	public async Task InvokeAsync_MsgPackAccept_OkValueResult_ConvertedToMsgPack()
	{
		// Results.Ok with value + MsgPack Accept → filter wraps in DirectMsgPackResult

		WebApplication app = await BuildRouteApp(static a => a.MapGet("/", static () => Results.Ok(new TestPayload { Name = "hello" })).WithMsgPackOutput());
		await using WebApplication _ = app;

		using HttpClient client = app.GetTestClient();
		using HttpRequestMessage request = new(HttpMethod.Get, "/");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MsgPackMimeType));
		using HttpResponseMessage response = await client.SendAsync(request, Current.CancellationToken);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		response.Content.Headers.ContentType?.MediaType.ShouldBe(MsgPackMimeType);
		byte[] bytes = await response.Content.ReadAsByteArrayAsync(Current.CancellationToken);
		TestPayload? deserialized = MessagePackSerializer.Deserialize<TestPayload>(bytes);
		deserialized?.Name.ShouldBe("hello");
	}

	[Fact]
	public async Task InvokeAsync_MsgPackAccept_CustomOptions_UsedForSerialization()
	{
		// Custom options passed to WithMsgPackOutput are forwarded to the serializer

		MessagePackSerializerOptions customOptions = MessagePackSerializerOptions.Default;
		WebApplication app = await BuildRouteApp(a => a.MapGet("/", () => Results.Ok(new TestPayload { Name = "custom" })).WithMsgPackOutput(customOptions));
		await using WebApplication _ = app;

		using HttpClient client = app.GetTestClient();
		using HttpRequestMessage request = new(HttpMethod.Get, "/");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MsgPackMimeType));
		using HttpResponseMessage response = await client.SendAsync(request, Current.CancellationToken);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		response.Content.Headers.ContentType?.MediaType.ShouldBe(MsgPackMimeType);
		byte[] bytes = await response.Content.ReadAsByteArrayAsync(Current.CancellationToken);
		TestPayload? deserialized = MessagePackSerializer.Deserialize<TestPayload>(bytes, customOptions);
		deserialized?.Name.ShouldBe("custom");
	}

	[Fact]
	public async Task WithMsgPackOutput_NullOptions_FallsBackToDefaultOptions()
	{
		// Passing null options → uses MessagePackSerializerOptions.Default

		WebApplication app = await BuildRouteApp(static a =>
			a.MapGet("/", static () => Results.Ok(new TestPayload { Name = "default" })).WithMsgPackOutput(null));
		await using WebApplication _ = app;

		using HttpClient client = app.GetTestClient();
		using HttpRequestMessage request = new(HttpMethod.Get, "/");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MsgPackMimeType));
		using HttpResponseMessage response = await client.SendAsync(request, Current.CancellationToken);

		response.Content.Headers.ContentType?.MediaType.ShouldBe(MsgPackMimeType);
		byte[] bytes = await response.Content.ReadAsByteArrayAsync(Current.CancellationToken);
		TestPayload? result = MessagePackSerializer.Deserialize<TestPayload>(bytes);
		result?.Name.ShouldBe("default");
	}

	[Fact]
	public async Task WithMsgPackOutput_OnRouteGroup_AppliesFilterToAllEndpoints()
	{
		// WithMsgPackOutput on a route group applies the filter to all endpoints in the group

		WebApplication app = await BuildRouteApp(static a =>
		{
			RouteGroupBuilder group = a.MapGroup("/items").WithMsgPackOutput();
			group.MapGet("/one", static IResult () => Results.Ok(new TestPayload { Name = "one" }));
			group.MapGet("/two", static IResult () => Results.Ok(new TestPayload { Name = "two" }));
		});
		await using WebApplication _ = app;

		using HttpClient client = app.GetTestClient();

		using HttpRequestMessage r1 = new(HttpMethod.Get, "/items/one");
		r1.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MsgPackMimeType));
		using HttpResponseMessage resp1 = await client.SendAsync(r1, Current.CancellationToken);
		resp1.Content.Headers.ContentType?.MediaType.ShouldBe(MsgPackMimeType);

		using HttpRequestMessage r2 = new(HttpMethod.Get, "/items/two");
		r2.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MsgPackMimeType));
		using HttpResponseMessage resp2 = await client.SendAsync(r2, Current.CancellationToken);
		resp2.Content.Headers.ContentType?.MediaType.ShouldBe(MsgPackMimeType);
	}
}

// ---------------------------------------------------------------------------
// DirectMsgPackResult (tested indirectly via MsgPackOutputFilter + WithMsgPackOutput)
// ---------------------------------------------------------------------------


public sealed class DirectMsgPackResultTests
{
	private const string MsgPackMimeType = "application/x-msgpack";

	private static async Task<(HttpClient Client, WebApplication App)> CreateApp(Action<WebApplication> configure)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();
		builder.WebHost.UseTestServer();
		builder.Services.AddRouting();
		WebApplication app = builder.Build();
		app.UseRouting();
		configure(app);
		await app.StartAsync();
		return (app.GetTestClient(), app);
	}

	[Fact]
	public async Task ExecuteAsync_NullValue_WritesStatusCodeOnly_NoBody()
	{
		// Ok<TestPayload?>(null) → DirectMsgPackResult(null) → no body, no content-type set

		(HttpClient client, WebApplication app) = await CreateApp(static a =>
			a.MapGet("/", static () => Results.Ok<TestPayload?>(null)).WithMsgPackOutput());
		await using WebApplication _ = app;

		using HttpRequestMessage request = new(HttpMethod.Get, "/");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MsgPackMimeType));
		using HttpResponseMessage response = await client.SendAsync(request, Current.CancellationToken);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		byte[] body = await response.Content.ReadAsByteArrayAsync(Current.CancellationToken);
		body.Length.ShouldBe(0);
	}

	[Fact]
	public async Task ExecuteAsync_NonNullValue_WritesMsgPackBodyWithCorrectContentType()
	{
		// DirectMsgPackResult with value → ContentType=application/x-msgpack, body serialized

		(HttpClient client, WebApplication app) = await CreateApp(static a =>
			a.MapGet("/", static () => Results.Ok(new TestPayload { Name = "direct" })).WithMsgPackOutput());
		await using WebApplication _ = app;

		using HttpRequestMessage request = new(HttpMethod.Get, "/");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MsgPackMimeType));
		using HttpResponseMessage response = await client.SendAsync(request, Current.CancellationToken);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		response.Content.Headers.ContentType?.MediaType.ShouldBe(MsgPackMimeType);
		byte[] bytes = await response.Content.ReadAsByteArrayAsync(Current.CancellationToken);
		bytes.Length.ShouldBeGreaterThan(0);
		TestPayload? deserialized = MessagePackSerializer.Deserialize<TestPayload>(bytes);
		deserialized?.Name.ShouldBe("direct");
	}

	[Fact]
	public async Task ExecuteAsync_StatusCodeFromWrappedResult_ReflectedInResponse()
	{
		// Status code of the original IResult (Created=201) flows through DirectMsgPackResult

		(HttpClient client, WebApplication app) = await CreateApp(static a =>
			a.MapGet("/", static () => Results.Created("/entities/1", new TestPayload { Name = "created" })).WithMsgPackOutput());
		await using WebApplication _ = app;

		using HttpRequestMessage request = new(HttpMethod.Get, "/");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MsgPackMimeType));
		using HttpResponseMessage response = await client.SendAsync(request, Current.CancellationToken);

		response.StatusCode.ShouldBe(HttpStatusCode.Created);
		response.Content.Headers.ContentType?.MediaType.ShouldBe(MsgPackMimeType);
	}
}

public sealed class MsgPackMiddlewareBehaviorTests
{

	private static async Task<WebApplication> CreateApp(Action<WebApplication> configure)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();
		builder.WebHost.UseTestServer();
		WebApplication app = builder.Build();
		configure(app);
		await app.StartAsync();
		return app;
	}

	private static OpenApiDocumentTransformerContext CreateOpenApiContext() => new()
	{
		DocumentName = "coverage",
		DescriptionGroups = [],
		ApplicationServices = null!
	};

	private sealed class CoverageController : ControllerBase;

	[Fact]
	public async Task MsgPackOutput_FilterUsesLaterAcceptValueAndPreservesExactStatusBodyAndHeaders()
	{
		await using WebApplication app = await CreateApp(static app =>
		{
			app.MapGet("/", static () => Results.Json(new MinimalMsgPackCoveragePayload("later"), statusCode: StatusCodes.Status202Accepted, contentType: "application/json")).WithMsgPackOutput();
		});
		using HttpRequestMessage request = new(HttpMethod.Get, "/");
		request.Headers.TryAddWithoutValidation("Accept", ["application/json", "application/x-msgpack"]);

		using HttpResponseMessage response = await app.GetTestClient().SendAsync(request, Current.CancellationToken);

		response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
		response.Content.Headers.ContentType?.MediaType.ShouldBe("application/x-msgpack");
		MinimalMsgPackCoveragePayload payload = MessagePackSerializer.Deserialize<MinimalMsgPackCoveragePayload>(await response.Content.ReadAsByteArrayAsync(Current.CancellationToken),
			MsgPackSerializerConfig.DateTimesAsStrings);

		payload.Name.ShouldBe("later");
	}

	[Fact]
	public async Task MsgPackOutput_NonJsonContentTypeRemainsUnchanged()
	{
		await using WebApplication app = await CreateApp(static app =>
		{
			app.MapGet("/", static () => Results.Text("plain-body", "text/plain", statusCode: StatusCodes.Status203NonAuthoritative))
				.WithMsgPackOutput();
		});
		using HttpRequestMessage request = new(HttpMethod.Get, "/");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/x-msgpack"));

		using HttpResponseMessage response = await app.GetTestClient().SendAsync(request, Current.CancellationToken);

		response.StatusCode.ShouldBe(HttpStatusCode.NonAuthoritativeInformation);
		response.Content.Headers.ContentType?.MediaType.ShouldBe("text/plain");
		(await response.Content.ReadAsStringAsync(Current.CancellationToken)).ShouldBe("plain-body");
	}

	[Fact]
	public async Task MsgPackOutput_NullStatusCodeUsesOkFallback()
	{
		await using WebApplication app = await CreateApp(static app =>
		{
			app.MapGet("/", static () => Results.Json(new MinimalMsgPackCoveragePayload("fallback"), contentType: "application/json"))
				.WithMsgPackOutput();
		});
		using HttpRequestMessage request = new(HttpMethod.Get, "/");
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/x-msgpack"));

		using HttpResponseMessage response = await app.GetTestClient().SendAsync(request, Current.CancellationToken);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		response.Content.Headers.ContentType?.MediaType.ShouldBe("application/x-msgpack");
	}

	[Fact]
	public async Task DirectMsgPack_NullValueSetsStatusWithoutContentTypeOrBody()
	{
		Type type = typeof(MsgPackOutputFilter).Assembly.GetType("CommonNetFuncs.Web.Api.MsgPack.DirectMsgPackResult", throwOnError: true)!;
		IResult result = (IResult)Activator.CreateInstance(
			type,
			BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
			binder: null,
			args: [null, StatusCodes.Status207MultiStatus, MsgPackSerializerConfig.DateTimesAsStrings],
			culture: null)!;
		DefaultHttpContext context = new();
		context.Response.Body = new MemoryStream();

		await result.ExecuteAsync(context);

		context.Response.StatusCode.ShouldBe(StatusCodes.Status207MultiStatus);
		context.Response.ContentType.ShouldBeNull();
		((MemoryStream)context.Response.Body).ToArray().ShouldBeEmpty();
	}

	[Fact]
	public async Task MsgPackOutput_ValueWithoutStatusContractDefaultsToOk()
	{
		MsgPackOutputFilter filter = new(MsgPackSerializerConfig.DateTimesAsStrings);
		DefaultHttpContext httpContext = new();
		httpContext.Request.Headers.Accept = "application/x-msgpack";
		EndpointFilterInvocationContext context = EndpointFilterInvocationContext.Create(httpContext, Array.Empty<object?>());

		ValueOnlyMsgPackResult original = new(new MinimalMsgPackCoveragePayload("statusless"));
		object? filtered = await filter.InvokeAsync(context, _ => ValueTask.FromResult<object?>(original));
		filtered.ShouldBeAssignableTo<IResult>();
		await ((IResult)filtered!).ExecuteAsync(httpContext);

		httpContext.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
		httpContext.Response.ContentType.ShouldBe("application/x-msgpack");
	}

	[Fact]
	public void MsgPackOutput_AcceptsNullHeaderEntryOnlyAfterLaterValidValue()
	{
		MethodInfo method = typeof(MsgPackOutputFilter).GetMethod("AcceptsMsgPack", BindingFlags.Static | BindingFlags.NonPublic)!;
		StringValues accept = new([null!, "APPLICATION/X-MSGPACK"]);

		bool result = (bool)method.Invoke(null, [accept])!;

		result.ShouldBeTrue();
	}

	[Fact]
	public async Task MsgPackRequest_CaseInsensitiveContentTypeTransformsExactBodyAndHeaders()
	{
		string? capturedContentType = null;
		long? capturedLength = null;
		string? capturedBody = null;
		RequestDelegate next = async context =>
		{
			capturedContentType = context.Request.ContentType;
			capturedLength = context.Request.ContentLength;
			using StreamReader reader = new(context.Request.Body);
			capturedBody = await reader.ReadToEndAsync(Current.CancellationToken);
			context.Response.StatusCode = StatusCodes.Status204NoContent;
		};
		MsgPackRequestMiddleware middleware = new(next);
		DefaultHttpContext context = new();
		byte[] encoded = MessagePackSerializer.ConvertFromJson("""{"name":"exact"}""");
		context.Request.ContentType = "Application/X-MsgPack";
		context.Request.ContentLength = encoded.Length;
		context.Request.Body = new MemoryStream(encoded);

		await middleware.InvokeAsync(context);

		capturedContentType.ShouldBe("application/json; charset=utf-8");
		capturedLength.ShouldBe(Encoding.UTF8.GetByteCount("""{"name":"exact"}"""));
		capturedBody.ShouldBe("""{"name":"exact"}""");
		context.Response.StatusCode.ShouldBe(StatusCodes.Status204NoContent);
	}

	[Fact]
	public async Task MsgPackRequest_EmptyMsgPackBodyKeepsHeadersAndCallsNext()
	{
		int calls = 0;
		MsgPackRequestMiddleware middleware = new(context =>
		{
			calls++;
			context.Response.StatusCode = StatusCodes.Status204NoContent;
			return Task.CompletedTask;
		}, options: null);
		DefaultHttpContext context = new();
		context.Request.ContentType = "application/x-msgpack";
		context.Request.ContentLength = 0;
		context.Request.Body = Stream.Null;

		await middleware.InvokeAsync(context);

		calls.ShouldBe(1);
		context.Request.ContentType.ShouldBe("application/x-msgpack");
		context.Request.ContentLength.ShouldBe(0);
	}

}

[MessagePackObject]
public sealed record MinimalMsgPackCoveragePayload([property: Key(0)] string Name);

internal sealed record ValueOnlyMsgPackResult(object? Value) : IValueHttpResult;
