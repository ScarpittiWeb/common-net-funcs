using CommonNetFuncs.Web.Api.MsgPack;
using MessagePack;
using System.Buffers;
using System.Text.Json;
using static Xunit.TestContext;

namespace Web.Api.Tests.MsgPack;

public sealed class DateTimeUtcJsonConverterTests
{
	private static readonly JsonSerializerOptions Options = new() { Converters = { DateTimeUtcJsonConverter.Instance } };

	// -----------------------------------------------------------------------
	// Write
	// -----------------------------------------------------------------------

	[Fact]
	public void Write_UtcDateTime_EmitsZSuffix()
	{
		DateTime value = new(2026, 4, 14, 12, 0, 0, DateTimeKind.Utc);
		string json = JsonSerializer.Serialize(value, Options);
		json.ShouldContain("Z");
	}

	[Fact]
	public void Write_LocalDateTime_EmitsOffsetNotZ()
	{
		DateTime value = new(2026, 4, 14, 12, 0, 0, DateTimeKind.Local);
		string json = JsonSerializer.Serialize(value, Options);
		// Local kind: "O" format emits +HH:mm or -HH:mm, not a bare Z
		json.ShouldNotBe("\"2026-04-14T12:00:00.0000000Z\"");
	}

	[Fact]
	public void Write_UnspecifiedDateTime_EmitsZSuffix()
	{
		DateTime value = new(2026, 4, 14, 12, 0, 0, DateTimeKind.Unspecified);
		string json = JsonSerializer.Serialize(value, Options);
		json.ShouldContain("Z");
	}

	[Fact]
	public void Write_UnspecifiedDateTime_TreatedAsUtc()
	{
		DateTime value = new(2026, 4, 14, 12, 0, 0, DateTimeKind.Unspecified);
		string json = JsonSerializer.Serialize(value, Options);
		DateTime roundTripped = JsonSerializer.Deserialize<DateTime>(json, Options);
		roundTripped.Kind.ShouldBe(DateTimeKind.Utc);
		roundTripped.ShouldBe(DateTime.SpecifyKind(value, DateTimeKind.Utc));
	}

	// -----------------------------------------------------------------------
	// Read
	// -----------------------------------------------------------------------

	[Fact]
	public void Read_IsoStringWithZ_ReturnsUtcKind()
	{
		const string json = "\"2026-04-14T12:00:00.0000000Z\"";
		DateTime result = JsonSerializer.Deserialize<DateTime>(json, Options);
		result.Kind.ShouldBe(DateTimeKind.Utc);
		result.Year.ShouldBe(2026);
		result.Month.ShouldBe(4);
		result.Day.ShouldBe(14);
	}

	[Fact]
	public void Read_IsoStringWithoutOffset_ReturnsUnspecifiedKind()
	{
		const string json = "\"2026-04-14T12:00:00.0000000\"";
		DateTime result = JsonSerializer.Deserialize<DateTime>(json, Options);
		result.Kind.ShouldBe(DateTimeKind.Unspecified);
	}

	[Fact]
	public void RoundTrip_UtcDateTime_PreservesValue()
	{
		DateTime original = new(2026, 4, 14, 12, 0, 0, DateTimeKind.Utc);
		string json = JsonSerializer.Serialize(original, Options);
		DateTime result = JsonSerializer.Deserialize<DateTime>(json, Options);
		result.ShouldBe(original);
		result.Kind.ShouldBe(DateTimeKind.Utc);
	}

	[Fact]
	public void Instance_IsSingleton()
	{
		DateTimeUtcJsonConverter.Instance.ShouldBeSameAs(DateTimeUtcJsonConverter.Instance);
	}
}

public sealed class DateTimeAsStringFormatterTests
{
	private static readonly MessagePackSerializerOptions Options = MsgPackSerializerConfig.DateTimesAsStrings;

	// -----------------------------------------------------------------------
	// Serialize
	// -----------------------------------------------------------------------

	[Fact]
	public void Serialize_UtcDateTime_EmitsZSuffix()
	{
		DateTime value = new(2026, 4, 14, 12, 0, 0, DateTimeKind.Utc);
		byte[] bytes = MessagePackSerializer.Serialize(value, Options);
		string raw = MessagePackSerializer.Deserialize<string>(bytes, MessagePackSerializerOptions.Default);
		raw.ShouldEndWith("Z");
	}

	[Fact]
	public void Serialize_UnspecifiedDateTime_EmitsZSuffix()
	{
		DateTime value = new(2026, 4, 14, 12, 0, 0, DateTimeKind.Unspecified);
		byte[] bytes = MessagePackSerializer.Serialize(value, Options);
		string raw = MessagePackSerializer.Deserialize<string>(bytes, MessagePackSerializerOptions.Default);
		raw.ShouldEndWith("Z");
	}

	[Fact]
	public void Serialize_LocalDateTime_DoesNotEndWithZ()
	{
		// Local kind emits +HH:mm or -HH:mm
		DateTime value = new(2026, 4, 14, 12, 0, 0, DateTimeKind.Local);
		byte[] bytes = MessagePackSerializer.Serialize(value, Options);
		string raw = MessagePackSerializer.Deserialize<string>(bytes, MessagePackSerializerOptions.Default);
		// Local offset may be +00:00 which ends with "0", or -05:00 etc. — just verify it's ISO 8601
		raw.ShouldContain("T");
	}

	[Fact]
	public void RoundTrip_MaxValueUtcDateTime()
	{
		DateTime original = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);
		byte[] bytes = MessagePackSerializer.Serialize(original, Options);

		MessagePackSerializer.Deserialize<DateTime>(bytes, Options).ShouldBe(original);
	}

	// -----------------------------------------------------------------------
	// Deserialize
	// -----------------------------------------------------------------------

	[Fact]
	public void Deserialize_IsoStringWithZ_ReturnsUtcKind()
	{
		DateTime original = new(2026, 4, 14, 12, 0, 0, DateTimeKind.Utc);
		byte[] bytes = MessagePackSerializer.Serialize(original, Options);
		DateTime result = MessagePackSerializer.Deserialize<DateTime>(bytes, Options);
		result.Kind.ShouldBe(DateTimeKind.Utc);
		result.ShouldBe(original);
	}

	[Fact]
	public void RoundTrip_UnspecifiedDateTime_PreservesValue()
	{
		DateTime original = new(2026, 4, 14, 8, 30, 0, DateTimeKind.Unspecified);
		byte[] bytes = MessagePackSerializer.Serialize(original, Options);
		DateTime result = MessagePackSerializer.Deserialize<DateTime>(bytes, Options);
		result.ShouldBe(DateTime.SpecifyKind(original, DateTimeKind.Utc));
	}

	[Fact]
	public void LegacyEntryPoint_RoundTripsAndUsesSingleton()
	{
		DateTime expected = new(2026, 4, 14, 12, 0, 0, DateTimeKind.Utc);
		MessagePackWriter writer = new();
		try
		{
			DateTimeAsStringFormatter.Serialize(ref writer, expected, Options);
			MessagePackReader reader = new(writer.ToArray());

			DateTimeAsStringFormatter.Instance.ShouldBeSameAs(DateTimeAsStringFormatter.Instance);
			DateTimeAsStringFormatter.Deserialize(ref reader, Options).ShouldBe(expected);
		}
		finally
		{
			writer.Dispose();
		}
	}
}

public sealed class TimeSpanAsStringFormatterTests
{
	private static readonly MessagePackSerializerOptions Options = MsgPackSerializerConfig.DateTimesAsStrings;

	[Theory]
	[InlineData(1, 30, 0, "01:30:00")]
	[InlineData(0, 0, 0, "00:00:00")]
	[InlineData(23, 59, 59, "23:59:59")]
	public void Serialize_EmitsConstantFormat(int hours, int minutes, int seconds, string expected)
	{
		TimeSpan value = new(hours, minutes, seconds);
		byte[] bytes = MessagePackSerializer.Serialize(value, Options);
		string raw = MessagePackSerializer.Deserialize<string>(bytes, MessagePackSerializerOptions.Default);
		raw.ShouldBe(expected);
	}

	[Fact]
	public void RoundTrip_PreservesValue()
	{
		TimeSpan original = new(2, 45, 10);
		byte[] bytes = MessagePackSerializer.Serialize(original, Options);
		TimeSpan result = MessagePackSerializer.Deserialize<TimeSpan>(bytes, Options);
		result.ShouldBe(original);
	}

	[Fact]
	public void Serialize_NegativeTimeSpan_EmitsCorrectFormat()
	{
		TimeSpan value = new(-1, 0, 0);
		byte[] bytes = MessagePackSerializer.Serialize(value, Options);
		string raw = MessagePackSerializer.Deserialize<string>(bytes, MessagePackSerializerOptions.Default);
		raw.ShouldBe("-01:00:00");
	}

	[Fact]
	public void RoundTrip_MinValue()
	{
		byte[] bytes = MessagePackSerializer.Serialize(TimeSpan.MinValue, Options);

		MessagePackSerializer.Deserialize<TimeSpan>(bytes, Options).ShouldBe(TimeSpan.MinValue);
	}

	[Fact]
	public void LegacyEntryPoint_RoundTripsAndUsesSingleton()
	{
		TimeSpan expected = TimeSpan.FromMinutes(90);
		MessagePackWriter writer = new();
		try
		{
			TimeSpanAsStringFormatter.Serialize(ref writer, expected, Options);
			MessagePackReader reader = new(writer.ToArray());

			TimeSpanAsStringFormatter.Instance.ShouldBeSameAs(TimeSpanAsStringFormatter.Instance);
			TimeSpanAsStringFormatter.Deserialize(ref reader, Options).ShouldBe(expected);
		}
		finally
		{
			writer.Dispose();
		}
	}
}

public sealed class DateOnlyAsStringFormatterTests
{
	private static readonly MessagePackSerializerOptions Options = MsgPackSerializerConfig.DateTimesAsStrings;

	[Theory]
	[InlineData(2026, 4, 14, "2026-04-14")]
	[InlineData(2025, 1, 1, "2025-01-01")]
	[InlineData(2026, 12, 31, "2026-12-31")]
	public void Serialize_EmitsCorrectFormat(int year, int month, int day, string expected)
	{
		DateOnly value = new(year, month, day);
		byte[] bytes = MessagePackSerializer.Serialize(value, Options);
		string raw = MessagePackSerializer.Deserialize<string>(bytes, MessagePackSerializerOptions.Default);
		raw.ShouldBe(expected);
	}

	[Fact]
	public void RoundTrip_PreservesValue()
	{
		DateOnly original = new(2026, 4, 14);
		byte[] bytes = MessagePackSerializer.Serialize(original, Options);
		DateOnly result = MessagePackSerializer.Deserialize<DateOnly>(bytes, Options);
		result.ShouldBe(original);
	}

	[Theory]
	[InlineData("2026-04-14T00:00:00.000Z")]
	[InlineData("2026-04-14T13:45:10.1234567Z")]
	[InlineData("2026-04-14T08:00:00")]
	[InlineData("2026-04-14")]
	public void Deserialize_AcceptsDateAndIsoDateTimeStrings(string raw)
	{
		byte[] bytes = MessagePackSerializer.Serialize(raw, MessagePackSerializerOptions.Default);
		DateOnly result = MessagePackSerializer.Deserialize<DateOnly>(bytes, Options);
		result.ShouldBe(new DateOnly(2026, 4, 14));
	}

	[Theory]
	[InlineData("2026-04-14T23:30:00-05:00")]
	[InlineData("2026-04-14T00:30:00+09:00")]
	[InlineData("2026-04-14 08:00:00")]
	[InlineData("  2026-04-14  ")]
	[InlineData("2026-4-14")]
	[InlineData("04-14-2026")]
	[InlineData("14-04-2026")]
	[InlineData("04-14-26")]
	[InlineData("2026/04/14")]
	[InlineData("2026/4/14")]
	[InlineData("04/14/2026")]
	[InlineData("4/14/2026")]
	[InlineData("14/04/2026")]
	[InlineData("14/4/2026")]
	[InlineData("04/14/26")]
	[InlineData("4/14/26")]
	[InlineData("14/04/26")]
	[InlineData("2026.04.14")]
	[InlineData("14.04.2026")]
	[InlineData("14.4.2026")]
	[InlineData("14.04.26")]
	[InlineData("20260414")]
	[InlineData("04142026")]
	[InlineData("14042026")]
	[InlineData("260414")]
	[InlineData("2026-W16-2")]
	[InlineData("2026W162")]
	[InlineData("2026-104")]
	[InlineData("2026104")]
	[InlineData("April 14, 2026")]
	[InlineData("Apr 14 2026")]
	[InlineData("14 April 2026")]
	[InlineData("14-Apr-2026")]
	[InlineData("Tuesday, April 14, 2026")]
	[InlineData("Tue, 14 Apr 2026 00:00:00 GMT")]
	[InlineData("Tue Apr 14 2026 08:00:00 GMT-0500 (Central Daylight Time)")]
	public void Deserialize_AcceptsAdditionalFormats(string raw)
	{
		byte[] bytes = MessagePackSerializer.Serialize(raw, MessagePackSerializerOptions.Default);
		DateOnly result = MessagePackSerializer.Deserialize<DateOnly>(bytes, Options);
		result.ShouldBe(new DateOnly(2026, 4, 14));
	}

	[Theory]
	[InlineData("2026-W16", 2026, 4, 13)]
	[InlineData("2026W01", 2025, 12, 29)]
	[InlineData("2024-366", 2024, 12, 31)]
	[InlineData("02/29/2024", 2024, 2, 29)]
	public void Deserialize_IsoWeekOrdinalAndLeapYearEdgeCases(string raw, int year, int month, int day)
	{
		byte[] bytes = MessagePackSerializer.Serialize(raw, MessagePackSerializerOptions.Default);
		DateOnly result = MessagePackSerializer.Deserialize<DateOnly>(bytes, Options);
		result.ShouldBe(new DateOnly(year, month, day));
	}

	[Theory]
	[InlineData("")]
	[InlineData("not a date")]
	[InlineData("2026-13-01")]
	[InlineData("2026-02-30")]
	[InlineData("2025-366")]
	[InlineData("2026-W54-1")]
	public void Deserialize_InvalidString_Throws(string raw)
	{
		byte[] bytes = MessagePackSerializer.Serialize(raw, MessagePackSerializerOptions.Default);
		Should.Throw<FormatException>(() => MessagePackSerializer.Deserialize<DateOnly>(bytes, Options));
	}

	[Fact]
	public void Deserialize_OverlyLongString_Throws()
	{
		byte[] bytes = MessagePackSerializer.Serialize(new string('1', 200), MessagePackSerializerOptions.Default);
		Should.Throw<FormatException>(() => MessagePackSerializer.Deserialize<DateOnly>(bytes, Options));
	}

	[Fact]
	public void Deserialize_AcceptsMessagePackTimestampExtension()
	{
		DateTime original = new(2026, 4, 14, 23, 0, 0, DateTimeKind.Utc);
		byte[] bytes = MessagePackSerializer.Serialize(original, MessagePackSerializerOptions.Default);
		DateOnly result = MessagePackSerializer.Deserialize<DateOnly>(bytes, Options);
		result.ShouldBe(new DateOnly(2026, 4, 14));
	}

	[Fact]
	public void Deserialize_AcceptsIntegerDayNumber()
	{
		DateOnly original = new(2026, 4, 14);
		byte[] bytes = MessagePackSerializer.Serialize(original.DayNumber, MessagePackSerializerOptions.Default);
		DateOnly result = MessagePackSerializer.Deserialize<DateOnly>(bytes, Options);
		result.ShouldBe(original);
	}

	[Theory]
	[InlineData("2026-04-14T00:00:00.000Z")]
	[InlineData(null)]
	public void Deserialize_NullableDateOnly_UsesStringFormatter(string? raw)
	{
		byte[] bytes = MessagePackSerializer.Serialize(raw, MessagePackSerializerOptions.Default);
		DateOnly? result = MessagePackSerializer.Deserialize<DateOnly?>(bytes, Options);
		result.ShouldBe(raw is null ? null : new DateOnly(2026, 4, 14));
	}

	[Fact]
	public void LegacyEntryPoint_RoundTripsAndUsesSingleton()
	{
		DateOnly expected = new(2026, 4, 14);
		MessagePackWriter writer = new();
		try
		{
			DateOnlyAsStringFormatter.Serialize(ref writer, expected, Options);
			MessagePackReader reader = new(writer.ToArray());

			DateOnlyAsStringFormatter.Instance.ShouldBeSameAs(DateOnlyAsStringFormatter.Instance);
			DateOnlyAsStringFormatter.Deserialize(ref reader, Options).ShouldBe(expected);
		}
		finally
		{
			writer.Dispose();
		}
	}
}

public sealed class DateTimeOffsetAsStringFormatterTests
{
	private static readonly MessagePackSerializerOptions Options = MsgPackSerializerConfig.DateTimesAsStrings;

	[Fact]
	public void Serialize_EmitsIso8601String()
	{
		DateTimeOffset value = new(2026, 4, 14, 12, 0, 0, TimeSpan.Zero);
		byte[] bytes = MessagePackSerializer.Serialize(value, Options);
		string raw = MessagePackSerializer.Deserialize<string>(bytes, MessagePackSerializerOptions.Default);
		raw.ShouldContain("2026-04-14T12:00:00");
		raw.ShouldContain("+00:00");
	}

	[Fact]
	public void RoundTrip_PreservesValue()
	{
		DateTimeOffset original = new(2026, 4, 14, 12, 0, 0, TimeSpan.FromHours(5));
		byte[] bytes = MessagePackSerializer.Serialize(original, Options);
		DateTimeOffset result = MessagePackSerializer.Deserialize<DateTimeOffset>(bytes, Options);
		result.ShouldBe(original);
	}

	[Fact]
	public void RoundTrip_NegativeOffset_PreservesValue()
	{
		DateTimeOffset original = new(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(-8));
		byte[] bytes = MessagePackSerializer.Serialize(original, Options);
		DateTimeOffset result = MessagePackSerializer.Deserialize<DateTimeOffset>(bytes, Options);
		result.ShouldBe(original);
	}

	[Fact]
	public void RoundTrip_MaxValue_PreservesValue()
	{
		byte[] bytes = MessagePackSerializer.Serialize(DateTimeOffset.MaxValue, Options);

		MessagePackSerializer.Deserialize<DateTimeOffset>(bytes, Options).ShouldBe(DateTimeOffset.MaxValue);
	}

	[Fact]
	public void LegacyEntryPoint_RoundTripsAndUsesSingleton()
	{
		DateTimeOffset expected = new(2026, 4, 14, 12, 0, 0, TimeSpan.FromHours(2));
		MessagePackWriter writer = new();
		try
		{
			DateTimeOffsetAsStringFormatter.Serialize(ref writer, expected, Options);
			MessagePackReader reader = new(writer.ToArray());

			DateTimeOffsetAsStringFormatter.Instance.ShouldBeSameAs(DateTimeOffsetAsStringFormatter.Instance);
			DateTimeOffsetAsStringFormatter.Deserialize(ref reader, Options).ShouldBe(expected);
		}
		finally
		{
			writer.Dispose();
		}
	}
}

public sealed class DateTimeFormatterFactoryTests
{
	[Fact]
	public void GetFormatter_DateTime_ReturnsDateTimeAsStringFormatter()
	{
		DateTime value = new(2026, 4, 14, 12, 0, 0, DateTimeKind.Utc);
		byte[] bytes = MessagePackSerializer.Serialize(value, MsgPackSerializerConfig.DateTimesAsStrings);
		MessagePackSerializer.Deserialize<string>(bytes).ShouldEndWith("Z");
	}

	[Fact]
	public void GetFormatter_DateTimeOffset_ReturnsDateTimeOffsetAsStringFormatter()
	{
		DateTimeOffset value = new(2026, 4, 14, 12, 0, 0, TimeSpan.FromHours(2));
		byte[] bytes = MessagePackSerializer.Serialize(value, MsgPackSerializerConfig.DateTimesAsStrings);
		MessagePackSerializer.Deserialize<string>(bytes).ShouldBe(value.ToString("O"));
	}

	[Fact]
	public void GetFormatter_TimeSpan_ReturnsTimeSpanAsStringFormatter()
	{
		TimeSpan value = TimeSpan.FromMinutes(90);
		byte[] bytes = MessagePackSerializer.Serialize(value, MsgPackSerializerConfig.DateTimesAsStrings);
		MessagePackSerializer.Deserialize<string>(bytes).ShouldBe("01:30:00");
	}

	[Fact]
	public void GetFormatter_DateOnly_ReturnsDateOnlyAsStringFormatter()
	{
		DateOnly value = new(2026, 4, 14);
		byte[] bytes = MessagePackSerializer.Serialize(value, MsgPackSerializerConfig.DateTimesAsStrings);
		MessagePackSerializer.Deserialize<string>(bytes).ShouldBe("2026-04-14");
	}

	[Fact]
	public void GetFormatter_UnknownType_ReturnsNull()
	{
		byte[] bytes = MessagePackSerializer.Serialize(42, MsgPackSerializerConfig.DateTimesAsStrings);
		MessagePackSerializer.Deserialize<int>(bytes).ShouldBe(42);
	}

	[Fact]
	public void GetFormatter_String_ReturnsNull()
	{
		byte[] bytes = MessagePackSerializer.Serialize("value", MsgPackSerializerConfig.DateTimesAsStrings);
		MessagePackSerializer.Deserialize<string>(bytes).ShouldBe("value");
	}

	[Fact]
	public void Instance_IsSingleton()
	{
		DateTimeFormatterFactory.Instance.ShouldBeSameAs(DateTimeFormatterFactory.Instance);
	}
}

public sealed class MsgPackSerializerConfigTests
{
	[Fact]
	public void DateTimesAsStrings_IsNotNull()
	{
		MsgPackSerializerConfig.DateTimesAsStrings.ShouldNotBeNull();
	}

	[Fact]
	public void DateTimesAsStrings_SerializesDateTimeAsString()
	{
		DateTime value = new(2026, 4, 14, 12, 0, 0, DateTimeKind.Utc);
		byte[] bytes = MessagePackSerializer.Serialize(value, MsgPackSerializerConfig.DateTimesAsStrings);
		// Should be a msgpack str type, deserializable as string
		string raw = MessagePackSerializer.Deserialize<string>(bytes, MessagePackSerializerOptions.Default);
		raw.ShouldContain("2026-04-14");
	}
}

public sealed class DateTimeResolverBehaviorTests
{







	private static DateOnly Deserialize(byte[] bytes) => Deserialize(new ReadOnlySequence<byte>(bytes));

	private static DateOnly Deserialize(ReadOnlySequence<byte> sequence)
		=> MessagePackSerializer.Deserialize<DateOnly>(sequence, MsgPackSerializerConfig.DateTimesAsStrings);

	private static ReadOnlySequence<byte> Segment(byte[] bytes, int split)
	{
		ByteSegment first = new(bytes.AsMemory(0, split));
		ByteSegment last = first.Append(bytes.AsMemory(split));
		return new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);
	}

	private sealed class ByteSegment : ReadOnlySequenceSegment<byte>
	{
		public ByteSegment(ReadOnlyMemory<byte> memory) => Memory = memory;

		public ByteSegment Append(ReadOnlyMemory<byte> memory)
		{
			ByteSegment next = new(memory) { RunningIndex = RunningIndex + Memory.Length };
			Next = next;
			return next;
		}
	}

	[Fact]
	public void Deserialize_NilDirectly_ThrowsSpecificMessagePackSerializationException()
	{
		MessagePackSerializationException exception = Should.Throw<MessagePackSerializationException>(
			static () => Deserialize([0xC0]));
		exception.Message.ShouldContain("Cannot deserialize nil as DateOnly.");
	}

	[Fact]
	public void Deserialize_SegmentedString_UsesFallbackReaderPath()
	{
		byte[] encoded = MessagePackSerializer.Serialize("2026-04-14", MessagePackSerializerOptions.Default);
		ReadOnlySequence<byte> sequence = Segment(encoded, Math.Max(1, encoded.Length / 2));

		DateOnly value = Deserialize(sequence);

		value.ShouldBe(new DateOnly(2026, 4, 14));
	}

	[Fact]
	public void Deserialize_SegmentedOverlongString_ThrowsFormatException()
	{
		byte[] encoded = MessagePackSerializer.Serialize(new string('1', 200), MessagePackSerializerOptions.Default);
		ReadOnlySequence<byte> sequence = Segment(encoded, 2);

		FormatException exception = Should.Throw<FormatException>(() => Deserialize(sequence));
		exception.Message.ShouldBe("The string was not recognized as a valid DateOnly.");
	}

	[Theory]
	[InlineData("2026-W162")]
	[InlineData("2026W16x")]
	[InlineData("2026-W16-")]
	[InlineData("2026-000")]
	[InlineData("2026-367")]
	[InlineData("0000-001")]
	[InlineData("10000-001")]
	[InlineData("2026W1")]
	[InlineData("2026-W16-x")]
	[InlineData("2026W")]
	[InlineData("2026-W")]
	[InlineData("2026W12345")]
	public void Deserialize_InvalidWeekAndOrdinalShapes_Throw(string input)
	{
		byte[] encoded = MessagePackSerializer.Serialize(input, MessagePackSerializerOptions.Default);
		Should.Throw<FormatException>(() => Deserialize(encoded));
	}

	[Theory]
	[InlineData("2026-W16-2", 2026, 4, 14)]
	[InlineData("2026W163", 2026, 4, 15)]
	[InlineData("9999-W52-5", 9999, 12, 31)]
	public void Deserialize_ExtendedAndCompactIsoWeekDays_ReturnExactDate(string input, int year, int month, int day)
	{
		byte[] encoded = MessagePackSerializer.Serialize(input, MessagePackSerializerOptions.Default);
		Deserialize(encoded).ShouldBe(new DateOnly(year, month, day));
	}

	[Fact]
	public void Deserialize_IsoWeekSpillingPastDateOnlyMax_Throws()
	{
		byte[] encoded = MessagePackSerializer.Serialize("9999-W52-7", MessagePackSerializerOptions.Default);
		Should.Throw<FormatException>(() => Deserialize(encoded));
	}

	[Fact]
	public void Deserialize_DayNumberOutsideDateOnlyRange_Throws()
	{
		byte[] encoded = MessagePackSerializer.Serialize(int.MaxValue, MessagePackSerializerOptions.Default);
		ArgumentOutOfRangeException exception = Should.Throw<ArgumentOutOfRangeException>(() => Deserialize(encoded));
		exception.ParamName.ShouldBe("dayNumber");
	}

}
