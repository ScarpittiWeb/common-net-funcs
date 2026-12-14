using BenchmarkDotNet.Attributes;
using CommonNetFuncs.Web.Api.MsgPack;
using MessagePack;
using Microsoft.Extensions.Primitives;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Formatters;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipelines;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace BenchmarkSuite;

[MemoryDiagnoser]
[RankColumn]
public class MsgPackScalarFormatterBenchmarks
{
	private static readonly MessagePackSerializerOptions LegacyOptions = new(
		MessagePackFormatterFactory.Combine(
			LegacyScalarFormatterFactory.Instance,
			MessagePackFormatterFactory.Default));

	private static readonly MessagePackSerializerOptions DecimalOptions = new(
		MessagePackFormatterFactory.Combine(
			DecimalFormatterFactory.Instance,
			MessagePackFormatterFactory.Default));

	private DateTime dateTime;
	private DateTimeOffset dateTimeOffset;
	private DateOnly dateOnly;
	private TimeSpan timeSpan;
	private decimal amount;

	[Params(ScalarKind.DateTime, ScalarKind.DateTimeOffset, ScalarKind.DateOnly, ScalarKind.TimeSpan, ScalarKind.Decimal)]
	public ScalarKind Kind { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		dateTime = new DateTime(2026, 12, 8, 9, 21, 23, 268, DateTimeKind.Utc).AddTicks(3512);
		dateTimeOffset = new DateTimeOffset(2026, 12, 8, 9, 21, 23, TimeSpan.FromHours(-5)).AddTicks(2683512);
		dateOnly = new DateOnly(2026, 12, 8);
		timeSpan = new TimeSpan(12, 23, 4, 5, 678);
		amount = 9876543210.123456789m;
	}

	[Benchmark(Baseline = true)]
	public byte[] StringFormatting() => Kind switch
	{
		ScalarKind.DateTime => MessagePackSerializer.Serialize(dateTime, LegacyOptions),
		ScalarKind.DateTimeOffset => MessagePackSerializer.Serialize(dateTimeOffset, LegacyOptions),
		ScalarKind.DateOnly => MessagePackSerializer.Serialize(dateOnly, LegacyOptions),
		ScalarKind.TimeSpan => MessagePackSerializer.Serialize(timeSpan, LegacyOptions),
		ScalarKind.Decimal => MessagePackSerializer.Serialize(amount, LegacyOptions),
		_ => throw new ArgumentOutOfRangeException(),
	};

	[Benchmark]
	public byte[] Utf8Formatting() => Kind switch
	{
		ScalarKind.DateTime => MessagePackSerializer.Serialize(dateTime, MsgPackSerializerConfig.DateTimesAsStrings),
		ScalarKind.DateTimeOffset => MessagePackSerializer.Serialize(dateTimeOffset, MsgPackSerializerConfig.DateTimesAsStrings),
		ScalarKind.DateOnly => MessagePackSerializer.Serialize(dateOnly, MsgPackSerializerConfig.DateTimesAsStrings),
		ScalarKind.TimeSpan => MessagePackSerializer.Serialize(timeSpan, MsgPackSerializerConfig.DateTimesAsStrings),
		ScalarKind.Decimal => MessagePackSerializer.Serialize(amount, DecimalOptions),
		_ => throw new ArgumentOutOfRangeException(),
	};

}

public enum ScalarKind
{
	DateTime,
	DateTimeOffset,
	DateOnly,
	TimeSpan,
	Decimal,
}

[MemoryDiagnoser]
[RankColumn]
public class MsgPackDecimalDeserializerBenchmarks
{
	private static readonly MessagePackSerializerOptions LegacyOptions = new(
		MessagePackFormatterFactory.Combine(
			LegacyScalarFormatterFactory.Instance,
			MessagePackFormatterFactory.Default));

	private static readonly MessagePackSerializerOptions DecimalOptions = new(
		MessagePackFormatterFactory.Combine(
			DecimalFormatterFactory.Instance,
			MessagePackFormatterFactory.Default));

	private byte[] encoded = null!;

	[GlobalSetup]
	public void Setup() => encoded = MessagePackSerializer.Serialize(2.71d);

	[Benchmark(Baseline = true)]
	public decimal StringParsing() => MessagePackSerializer.Deserialize<decimal>(encoded, LegacyOptions);

	[Benchmark]
	public decimal SpanParsing() => MessagePackSerializer.Deserialize<decimal>(encoded, DecimalOptions);
}

[MemoryDiagnoser]
[RankColumn]
public class MsgPackAcceptHeaderBenchmarks
{
	[Params(AcceptHeaderCase.Empty, AcceptHeaderCase.Json, AcceptHeaderCase.MsgPack, AcceptHeaderCase.Multiple, AcceptHeaderCase.Unsupported)]
	public AcceptHeaderCase Case { get; set; }

	private StringValues accept;

	[GlobalSetup]
	public void Setup()
	{
		accept = Case switch
		{
			AcceptHeaderCase.Empty => StringValues.Empty,
			AcceptHeaderCase.Json => "application/json",
			AcceptHeaderCase.MsgPack => "application/x-msgpack",
			AcceptHeaderCase.Multiple => new StringValues(["application/json", "application/x-msgpack;q=0.9"]),
			AcceptHeaderCase.Unsupported => "text/plain",
			_ => throw new ArgumentOutOfRangeException(),
		};
	}

	[Benchmark(Baseline = true)]
	public int StringJoinAndLower()
	{
		string header = accept.ToString();
		return DetermineLegacy(header);
	}

	[Benchmark]
	public int DirectOrdinalScan() => DetermineDirect(accept);

	private static int DetermineLegacy(string acceptHeader)
	{
		if (string.IsNullOrWhiteSpace(acceptHeader))
		{
			return 0;
		}

		string normalized = acceptHeader.ToLowerInvariant();
		if (normalized.Contains("application/x-msgpack") || normalized.Contains("application/msgpack"))
		{
			return 1;
		}

		return normalized.Contains("application/json") ||
			normalized.Contains("application/x-ndjson") ||
			normalized.Contains("*/*") ||
			normalized.Contains("application/*") ? 0 : 2;
	}

	private static int DetermineDirect(StringValues acceptHeader)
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
				return 1;
			}

			acceptsJson |= value.Contains("application/json", StringComparison.OrdinalIgnoreCase) ||
				value.Contains("application/x-ndjson", StringComparison.OrdinalIgnoreCase) ||
				value.Contains("*/*", StringComparison.OrdinalIgnoreCase) ||
				value.Contains("application/*", StringComparison.OrdinalIgnoreCase);
		}

		return !hasHeader || acceptsJson ? 0 : 2;
	}

}

public enum AcceptHeaderCase
{
	Empty,
	Json,
	MsgPack,
	Multiple,
	Unsupported,
}

[MemoryDiagnoser]
[RankColumn]
public class MsgPackFormatterOptionsBenchmarks
{
	private readonly BenchmarkOutputFormatter formatter = new();
	private readonly ConcurrentDictionary<Type, FormatterOptionsAccessor> cache = new();

	[Benchmark(Baseline = true)]
	public MessagePackSerializerOptions? ReflectEveryTime()
	{
		FieldInfo? field = formatter.GetType()
			.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
			.FirstOrDefault(static field => field.FieldType == typeof(MessagePackSerializerOptions));

		return field?.GetValue(formatter) as MessagePackSerializerOptions;
	}

	[Benchmark]
	public MessagePackSerializerOptions? CachedField()
	{
		FormatterOptionsAccessor accessor = cache.GetOrAdd(
			formatter.GetType(),
			static type => new FormatterOptionsAccessor(
				type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
					.FirstOrDefault(static field => field.FieldType == typeof(MessagePackSerializerOptions))));

		return accessor.Field?.GetValue(formatter) as MessagePackSerializerOptions;
	}

	private sealed class FormatterOptionsAccessor(FieldInfo? field)
	{
		internal FieldInfo? Field { get; } = field;
	}

	private sealed class BenchmarkOutputFormatter : OutputFormatter
	{
		private readonly MessagePackSerializerOptions options = MessagePackSerializerOptions.Default;

		public BenchmarkOutputFormatter() => SupportedMediaTypes.Add("application/x-msgpack");

		public override Task WriteResponseBodyAsync(OutputFormatterWriteContext context)
			=> Task.CompletedTask;
	}
}

[MemoryDiagnoser]
[RankColumn]
public class MsgPackRequestBodyBenchmarks
{
	[Params(100, 1_024, 4_096, 16_384, 65_536, 80_000, 90_000, 100_000)]
	public int StringLength { get; set; }

	private byte[] encoded = null!;

	[GlobalSetup]
	public void Setup() => encoded = MessagePackSerializer.Serialize(new string('x', StringLength));

	[Benchmark(Baseline = true)]
	public async Task<byte[]> CopiedToMemoryStream()
	{
		await using MemoryStream source = new(encoded, writable: false);
		using MemoryStream copy = new(encoded.Length);
		await source.CopyToAsync(copy);

		object? value = MessagePackSerializer.Deserialize<object>(copy.GetBuffer().AsSpan(0, (int)copy.Length));
		return JsonSerializer.SerializeToUtf8Bytes(value);
	}

	[Benchmark]
	public async Task<byte[]> DirectStreamDeserialize()
	{
		await using MemoryStream source = new(encoded, writable: false);
		object? value = await MessagePackSerializer.DeserializeAsync<object>(source);
		return JsonSerializer.SerializeToUtf8Bytes(value);
	}
}

[MemoryDiagnoser]
[RankColumn]
public class MsgPackStreamingBenchmarks
{
	private const int ItemCount = 100;

	private StreamingPayload[] items = null!;
	private PipeWriter pipeWriter = null!;

	[GlobalSetup]
	public void Setup()
	{
		items = new StreamingPayload[ItemCount];
		for (int i = 0; i < items.Length; i++)
		{
			items[i] = new StreamingPayload
			{
				Id = i,
				Name = $"Item {i:D3}",
				Created = new DateTime(2026, 12, 8, 9, 21, 23, DateTimeKind.Utc).AddMinutes(i),
				Value = i * 1.23456789m,
			};
		}

		pipeWriter = PipeWriter.Create(Stream.Null);
	}

	[GlobalCleanup]
	public async Task Cleanup() => await pipeWriter.CompleteAsync();

	[Benchmark(Baseline = true, OperationsPerInvoke = ItemCount)]
	public async Task Current_PerItemStream()
	{
		ArrayBufferWriter<byte> buffer = new();
		foreach (StreamingPayload item in items)
		{
			buffer.ResetWrittenCount();
			MessagePackSerializer.Serialize(buffer, item, MessagePackSerializerOptions.Default);
			await Stream.Null.WriteAsync(buffer.WrittenMemory).ConfigureAwait(false);
			await Stream.Null.FlushAsync().ConfigureAwait(false);
		}
	}

	[Benchmark(OperationsPerInvoke = ItemCount)]
	public Task V4_StreamMessages()
		=> MessagePackSerializer.SerializeMessagesAsync(Stream.Null, GetItemsAsync(), MessagePackSerializerOptions.Default, CancellationToken.None);

	[Benchmark(OperationsPerInvoke = ItemCount)]
	public async Task V4_PerItemStreamAsync()
	{
		foreach (StreamingPayload item in items)
		{
			await MessagePackSerializer.SerializeAsync(Stream.Null, item, MessagePackSerializerOptions.Default, CancellationToken.None).ConfigureAwait(false);
		}
	}

	[Benchmark(OperationsPerInvoke = ItemCount)]
	public async Task V4_PerItemPipeWriterAsync()
	{
		foreach (StreamingPayload item in items)
		{
			await MessagePackSerializer.SerializeAsync(pipeWriter, item, MessagePackSerializerOptions.Default, CancellationToken.None).ConfigureAwait(false);
		}
	}

	[Benchmark(OperationsPerInvoke = ItemCount)]
	public Task V4_PipeWriterMessages()
		=> MessagePackSerializer.SerializeMessagesAsync(pipeWriter, GetItemsAsync(), MessagePackSerializerOptions.Default, CancellationToken.None);

	private async IAsyncEnumerable<StreamingPayload> GetItemsAsync()
	{
		foreach (StreamingPayload item in items)
		{
			yield return item;
		}

		await Task.CompletedTask;
	}
}

[MessagePackObject]
public sealed partial class StreamingPayload
{
	[Key(0)]
	public int Id { get; set; }

	[Key(1)]
	public string Name { get; set; } = string.Empty;

	[Key(2)]
	public DateTime Created { get; set; }

	[Key(3)]
	public decimal Value { get; set; }
}

#pragma warning disable MsgPack104 // These scalar formatters intentionally define their own string wire form.

public sealed partial class LegacyScalarFormatterFactory : MessagePackFormatterFactory
{
	public static readonly LegacyScalarFormatterFactory Instance = new();

	public override object? CreateFormatter<TWriteBuffer, TReadBuffer>(Type type)
	{
		if (type == typeof(DateTime))
		{
			return new LegacyDateTimeFormatter<TWriteBuffer, TReadBuffer>();
		}
		if (type == typeof(DateTimeOffset))
		{
			return new LegacyDateTimeOffsetFormatter<TWriteBuffer, TReadBuffer>();
		}
		if (type == typeof(DateOnly))
		{
			return new LegacyDateOnlyFormatter<TWriteBuffer, TReadBuffer>();
		}
		if (type == typeof(TimeSpan))
		{
			return new LegacyTimeSpanFormatter<TWriteBuffer, TReadBuffer>();
		}
		if (type == typeof(decimal))
		{
			return new LegacyDecimalFormatter<TWriteBuffer, TReadBuffer>();
		}
		return null;
	}
}

public sealed partial class LegacyDateTimeFormatter<TWriteBuffer, TReadBuffer> : IMessagePackFormatter<TWriteBuffer, TReadBuffer, DateTime>
{
	public void Initialize(MessagePackFormatterResolver resolver) { }

	public void Serialize(ref TWriteBuffer buffer, ref SerializeState state, DateTime value)
	{
		if (value.Kind == DateTimeKind.Unspecified)
		{
			value = DateTime.SpecifyKind(value, DateTimeKind.Utc);
		}

		buffer.WriteString(value.ToString("O", CultureInfo.InvariantCulture));
	}

	public void Deserialize(ref TReadBuffer buffer, ref DeserializeState state, ref DateTime value)
		=> value = DateTime.Parse(buffer.ReadString()!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}

public sealed partial class LegacyDateTimeOffsetFormatter<TWriteBuffer, TReadBuffer> : IMessagePackFormatter<TWriteBuffer, TReadBuffer, DateTimeOffset>
{
	public void Initialize(MessagePackFormatterResolver resolver) { }

	public void Serialize(ref TWriteBuffer buffer, ref SerializeState state, DateTimeOffset value)
		=> buffer.WriteString(value.ToString("O", CultureInfo.InvariantCulture));

	public void Deserialize(ref TReadBuffer buffer, ref DeserializeState state, ref DateTimeOffset value)
		=> value = DateTimeOffset.Parse(buffer.ReadString()!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}

public sealed partial class LegacyDateOnlyFormatter<TWriteBuffer, TReadBuffer> : IMessagePackFormatter<TWriteBuffer, TReadBuffer, DateOnly>
{
	public void Initialize(MessagePackFormatterResolver resolver) { }

	public void Serialize(ref TWriteBuffer buffer, ref SerializeState state, DateOnly value)
		=> buffer.WriteString(value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

	public void Deserialize(ref TReadBuffer buffer, ref DeserializeState state, ref DateOnly value)
		=> value = DateOnly.Parse(buffer.ReadString()!, CultureInfo.InvariantCulture);
}

public sealed partial class LegacyTimeSpanFormatter<TWriteBuffer, TReadBuffer> : IMessagePackFormatter<TWriteBuffer, TReadBuffer, TimeSpan>
{
	public void Initialize(MessagePackFormatterResolver resolver) { }

	public void Serialize(ref TWriteBuffer buffer, ref SerializeState state, TimeSpan value)
		=> buffer.WriteString(value.ToString("c", CultureInfo.InvariantCulture));

	public void Deserialize(ref TReadBuffer buffer, ref DeserializeState state, ref TimeSpan value)
		=> value = TimeSpan.Parse(buffer.ReadString()!, CultureInfo.InvariantCulture);
}

public sealed partial class LegacyDecimalFormatter<TWriteBuffer, TReadBuffer> : IMessagePackFormatter<TWriteBuffer, TReadBuffer, decimal>
{
	public void Initialize(MessagePackFormatterResolver resolver) { }

	public void Serialize(ref TWriteBuffer buffer, ref SerializeState state, decimal value)
		=> buffer.WriteString(value.ToString(CultureInfo.InvariantCulture));

	public void Deserialize(ref TReadBuffer buffer, ref DeserializeState state, ref decimal value)
	{
		MessagePackType type = buffer.TryPeek(out byte code) ? MessagePackCode.ToMessagePackType(code) : throw new MessagePackSerializationException("Cannot deserialize decimal from an empty buffer.");
		if (type == MessagePackType.Float)
		{
			value = decimal.Parse(buffer.ReadDouble().ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
			return;
		}

		value = type == MessagePackType.Integer
			? buffer.ReadInt64()
			: decimal.Parse(buffer.ReadString()!, CultureInfo.InvariantCulture);
	}
}

#pragma warning restore MsgPack104
