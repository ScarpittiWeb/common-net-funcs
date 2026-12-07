using BenchmarkDotNet.Attributes;
using System;

namespace BenchmarkSuite;

/// <summary>
/// Benchmarks for MessagePack DateTime resolver implementations.
/// Tests the efficiency of different approaches to GetFormatter&lt;T&gt;.
/// </summary>
[RankColumn]
[MemoryDiagnoser]
public class MsgPackResolverBenchmarks
{
	private CurrentResolver currentResolver = null!;
	private CachedResolver cachedResolver = null!;

	[GlobalSetup]
	public void Setup()
	{
		currentResolver = new CurrentResolver();
		cachedResolver = new CachedResolver();
	}

	#region Current Implementation Tests

	[Benchmark(Baseline = true)]
	public static object? Current_DateTime()
	{
		return CurrentResolver.GetFormatter<DateTime>();
	}

	[Benchmark]
	public static object? Current_DateTimeOffset()
	{
		return CurrentResolver.GetFormatter<DateTimeOffset>();
	}

	[Benchmark]
	public static object? Current_TimeSpan()
	{
		return CurrentResolver.GetFormatter<TimeSpan>();
	}

	[Benchmark]
	public static object? Current_DateOnly()
	{
		return CurrentResolver.GetFormatter<DateOnly>();
	}

	[Benchmark]
	public static object? Current_String()
	{
		return CurrentResolver.GetFormatter<string>();
	}

	#endregion

	#region Cached Implementation Tests

	[Benchmark]
	public static object? Cached_DateTime()
	{
		return CachedResolver.GetFormatter<DateTime>();
	}

	[Benchmark]
	public static object? Cached_DateTimeOffset()
	{
		return CachedResolver.GetFormatter<DateTimeOffset>();
	}

	[Benchmark]
	public static object? Cached_TimeSpan()
	{
		return CachedResolver.GetFormatter<TimeSpan>();
	}

	[Benchmark]
	public static object? Cached_DateOnly()
	{
		return CachedResolver.GetFormatter<DateOnly>();
	}

	[Benchmark]
	public static object? Cached_String()
	{
		return CachedResolver.GetFormatter<string>();
	}

	#endregion
}

/// <summary>
/// Current implementation using Type.GetTypeCode switch.
/// Evaluated on every call.
/// </summary>
public sealed class CurrentResolver
{
	public static object? GetFormatter<T>()
	{
		return Type.GetTypeCode(typeof(T)) switch
		{
			TypeCode.DateTime => DateTimeAsStringFormatterStub.Instance,
			TypeCode.Object when typeof(T) == typeof(DateTimeOffset) => DateTimeOffsetAsStringFormatterStub.Instance,
			TypeCode.Object when typeof(T) == typeof(TimeSpan) => TimeSpanAsStringFormatterStub.Instance,
			TypeCode.Object when typeof(T) == typeof(DateOnly) => DateOnlyAsStringFormatterStub.Instance,
			_ => null,
		};
	}
}

/// <summary>
/// Optimized implementation using static generic caching.
/// The switch is evaluated only once per type, at class initialization.
/// Subsequent calls just return a cached reference.
/// </summary>
public sealed class CachedResolver
{
	public static object? GetFormatter<T>()
	{
		return CachedFormatter<T>.Value;
	}

	// Static generic class pattern: one instance per type, initialized once
	private static class CachedFormatter<T>
	{
		public static readonly object? Value = GetFormatterInternal();

		private static object? GetFormatterInternal()
		{
			return Type.GetTypeCode(typeof(T)) switch
			{
				TypeCode.DateTime => DateTimeAsStringFormatterStub.Instance,
				TypeCode.Object when typeof(T) == typeof(DateTimeOffset) => DateTimeOffsetAsStringFormatterStub.Instance,
				TypeCode.Object when typeof(T) == typeof(TimeSpan) => TimeSpanAsStringFormatterStub.Instance,
				TypeCode.Object when typeof(T) == typeof(DateOnly) => DateOnlyAsStringFormatterStub.Instance,
				_ => null,
			};
		}
	}
}

// Stub formatters for benchmarking purposes (avoid adding reference to actual DateTimeResolver)
public sealed class DateTimeAsStringFormatterStub
{
	public static readonly DateTimeAsStringFormatterStub Instance = new();
}

public sealed class DateTimeOffsetAsStringFormatterStub
{
	public static readonly DateTimeOffsetAsStringFormatterStub Instance = new();
}

public sealed class TimeSpanAsStringFormatterStub
{
	public static readonly TimeSpanAsStringFormatterStub Instance = new();
}

public sealed class DateOnlyAsStringFormatterStub
{
	public static readonly DateOnlyAsStringFormatterStub Instance = new();
}
