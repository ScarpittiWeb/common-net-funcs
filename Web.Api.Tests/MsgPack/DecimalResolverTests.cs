using CommonNetFuncs.Web.Api.MsgPack;
using MessagePack;
using MessagePack.Formatters;
using System.Buffers;
using System.Globalization;
using static Xunit.TestContext;

namespace Web.Api.Tests.MsgPack;

public sealed class FlexibleDecimalFormatterTests
{
	private static readonly MessagePackSerializerOptions Options = new(
		MessagePackFormatterFactory.Combine(
			FlexibleDecimalResolver.Instance,
			MessagePackFormatterFactory.Default));

	// -----------------------------------------------------------------------
	// Serialize
	// -----------------------------------------------------------------------

	[Theory]
	[InlineData("0")]
	[InlineData("1.23")]
	[InlineData("-9999999999999999999999999999")]
	[InlineData("79228162514264337593543950335")] // decimal.MaxValue
	public void Serialize_WritesStringRepresentation(string valueStr)
	{
		decimal value = decimal.Parse(valueStr, CultureInfo.InvariantCulture);

		byte[] bytes = Serialize(value);
		string result = MessagePackSerializer.Deserialize<string>(bytes, Options);

		result.ShouldBe(value.ToString(CultureInfo.InvariantCulture));
	}

	// -----------------------------------------------------------------------
	// Deserialize – string encoding (C# round-trip)
	// -----------------------------------------------------------------------

	[Theory]
	[InlineData("0")]
	[InlineData("1.23")]
	[InlineData("-1.23")]
	[InlineData("79228162514264337593543950335")]
	public void Deserialize_FromString_ReturnsCorrectDecimal(string valueStr)
	{
		decimal expected = decimal.Parse(valueStr, CultureInfo.InvariantCulture);
		byte[] bytes = MessagePackSerializer.Serialize(valueStr, Options);

		decimal result = Deserialize(bytes);

		result.ShouldBe(expected);
	}

	// -----------------------------------------------------------------------
	// Deserialize – integer encoding (JS path)
	// -----------------------------------------------------------------------

	[Theory]
	[InlineData(0L)]
	[InlineData(42L)]
	[InlineData(-100L)]
	[InlineData(long.MaxValue)]
	[InlineData(long.MinValue)]
	public void Deserialize_FromInteger_ReturnsCorrectDecimal(long intValue)
	{
		byte[] bytes = MessagePackSerializer.Serialize(intValue, Options);

		decimal result = Deserialize(bytes);

		result.ShouldBe(intValue);
	}

	// -----------------------------------------------------------------------
	// Deserialize – float encoding (JS path)
	// -----------------------------------------------------------------------

	[Theory]
	[InlineData(0.0)]
	[InlineData(1.5)]
	[InlineData(-3.14)]
	public void Deserialize_FromFloat_ReturnsCorrectDecimal(double floatValue)
	{
		byte[] bytes = MessagePackSerializer.Serialize(floatValue, Options);

		decimal result = Deserialize(bytes);

		result.ShouldBe(decimal.Parse(floatValue.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
	}

	// -----------------------------------------------------------------------
	// Singleton
	// -----------------------------------------------------------------------

	[Fact]
	public void LegacyEntryPoint_RoundTripsAndUsesSingleton()
	{
		const decimal expected = 12.5m;
		MessagePackWriter writer = new();
		try
		{
			DecimalFormatter.Instance.Serialize(ref writer, expected, Options);
			MessagePackReader reader = new(writer.ToArray());

			DecimalFormatter.Instance.ShouldBeSameAs(DecimalFormatter.Instance);
			DecimalFormatter.Instance.Deserialize(ref reader, Options).ShouldBe(expected);
		}
		finally
		{
			writer.Dispose();
		}
	}

	// -----------------------------------------------------------------------
	// Helpers
	// -----------------------------------------------------------------------

	private static byte[] Serialize(decimal value)
		=> MessagePackSerializer.Serialize(value, Options);

	private static decimal Deserialize(byte[] bytes)
		=> MessagePackSerializer.Deserialize<decimal>(bytes, Options);
}

public sealed class FlexibleNullableDecimalFormatterTests
{
	private static readonly MessagePackSerializerOptions Options = new(
		MessagePackFormatterFactory.Combine(
			FlexibleDecimalResolver.Instance,
			MessagePackFormatterFactory.Default));

	// -----------------------------------------------------------------------
	// Serialize – null
	// -----------------------------------------------------------------------

	[Fact]
	public void Serialize_NullValue_WritesNil()
	{
		byte[] bytes = Serialize(null);
		MessagePackReader reader = new(bytes);
		reader.TryReadNil().ShouldBeTrue();
	}

	// -----------------------------------------------------------------------
	// Serialize – non-null
	// -----------------------------------------------------------------------

	[Theory]
	[InlineData("1.23")]
	[InlineData("0")]
	[InlineData("-99.99")]
	public void Serialize_NonNullValue_WritesStringRepresentation(string valueStr)
	{
		decimal? value = decimal.Parse(valueStr, CultureInfo.InvariantCulture);

		byte[] bytes = Serialize(value);
		string result = MessagePackSerializer.Deserialize<string>(bytes, Options);

		result.ShouldBe(value.Value.ToString(CultureInfo.InvariantCulture));
	}

	// -----------------------------------------------------------------------
	// Deserialize – nil
	// -----------------------------------------------------------------------

	[Fact]
	public void Deserialize_FromNil_ReturnsNull()
	{
		byte[] bytes = MessagePackSerializer.Serialize<decimal?>(null, MessagePackSerializerOptions.Default);
		decimal? result = Deserialize(bytes);

		result.ShouldBeNull();
	}

	// -----------------------------------------------------------------------
	// Deserialize – string
	// -----------------------------------------------------------------------

	[Theory]
	[InlineData("1.23")]
	[InlineData("0")]
	[InlineData("-5.5")]
	public void Deserialize_FromString_ReturnsCorrectNullableDecimal(string valueStr)
	{
		decimal expected = decimal.Parse(valueStr, CultureInfo.InvariantCulture);
		byte[] bytes = MessagePackSerializer.Serialize(valueStr, Options);

		decimal? result = Deserialize(bytes);

		result.ShouldBe(expected);
	}

	// -----------------------------------------------------------------------
	// Deserialize – integer
	// -----------------------------------------------------------------------

	[Theory]
	[InlineData(0L)]
	[InlineData(7L)]
	[InlineData(-7L)]
	public void Deserialize_FromInteger_ReturnsCorrectNullableDecimal(long intValue)
	{
		byte[] bytes = MessagePackSerializer.Serialize(intValue, Options);

		decimal? result = Deserialize(bytes);

		result.ShouldBe(intValue);
	}

	// -----------------------------------------------------------------------
	// Deserialize – float
	// -----------------------------------------------------------------------

	[Theory]
	[InlineData(0.0)]
	[InlineData(2.5)]
	[InlineData(-1.1)]
	public void Deserialize_FromFloat_ReturnsCorrectNullableDecimal(double floatValue)
	{
		byte[] bytes = MessagePackSerializer.Serialize(floatValue, Options);

		decimal? result = Deserialize(bytes);

		result.ShouldBe(decimal.Parse(floatValue.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
	}

	// -----------------------------------------------------------------------
	// Singleton
	// -----------------------------------------------------------------------

	[Fact]
	public void LegacyEntryPoint_RoundTripsAndUsesSingleton()
	{
		decimal? expected = 7.25m;
		MessagePackWriter writer = new();
		try
		{
			NullableDecimalFormatter.Instance.Serialize(ref writer, expected, Options);
			MessagePackReader reader = new(writer.ToArray());

			NullableDecimalFormatter.Instance.ShouldBeSameAs(NullableDecimalFormatter.Instance);
			NullableDecimalFormatter.Instance.Deserialize(ref reader, Options).ShouldBe(expected);
		}
		finally
		{
			writer.Dispose();
		}
	}

	// -----------------------------------------------------------------------
	// Helpers
	// -----------------------------------------------------------------------

	private static byte[] Serialize(decimal? value)
		=> MessagePackSerializer.Serialize(value, Options);

	private static decimal? Deserialize(byte[] bytes)
		=> MessagePackSerializer.Deserialize<decimal?>(bytes, Options);
}

public sealed class FlexibleDecimalResolverTests
{
	// -----------------------------------------------------------------------
	// GetFormatter<TNumber>
	// -----------------------------------------------------------------------

	[Fact]
	public void GetFormatter_ForDecimal_ReturnsFlexibleDecimalFormatter()
	{
		const decimal value = 12.5m;
		MessagePackSerializerOptions options = new(
			MessagePackFormatterFactory.Combine(FlexibleDecimalResolver.Instance, MessagePackFormatterFactory.Default));
		MessagePackSerializer.Deserialize<string>(MessagePackSerializer.Serialize(value, options)).ShouldBe("12.5");
	}

	[Fact]
	public void GetFormatter_ForNullableDecimal_ReturnsFlexibleNullableDecimalFormatter()
	{
		decimal? value = 7.25m;
		MessagePackSerializerOptions options = new(
			MessagePackFormatterFactory.Combine(FlexibleDecimalResolver.Instance, MessagePackFormatterFactory.Default));
		MessagePackSerializer.Deserialize<string>(MessagePackSerializer.Serialize(value, options)).ShouldBe("7.25");
	}

	[Fact]
	public void GetFormatter_ForUnrelatedType_ReturnsNull()
	{
		MessagePackSerializerOptions options = new(
			MessagePackFormatterFactory.Combine(FlexibleDecimalResolver.Instance, MessagePackFormatterFactory.Default));
		MessagePackSerializer.Deserialize<string>(MessagePackSerializer.Serialize("value", options)).ShouldBe("value");
	}

	[Fact]
	public void GetFormatter_ForInt_ReturnsNull()
	{
		MessagePackSerializerOptions options = new(
			MessagePackFormatterFactory.Combine(FlexibleDecimalResolver.Instance, MessagePackFormatterFactory.Default));
		MessagePackSerializer.Deserialize<int>(MessagePackSerializer.Serialize(42, options)).ShouldBe(42);
	}

	// -----------------------------------------------------------------------
	// Singleton
	// -----------------------------------------------------------------------

	[Fact]
	public void Instance_IsSingleton()
	{
		FlexibleDecimalResolver.Instance.ShouldBeSameAs(FlexibleDecimalResolver.Instance);
	}

	// -----------------------------------------------------------------------
	// End-to-end: resolver used inside a CompositeResolver
	// -----------------------------------------------------------------------

	[Fact]
	public void EndToEnd_DecimalRoundTrip_WithCompositeResolver()
	{
		MessagePackSerializerOptions options = new(
			MessagePackFormatterFactory.Combine(FlexibleDecimalResolver.Instance, MessagePackFormatterFactory.Default));

		const decimal original = 123.456m;
		byte[] bytes = MessagePackSerializer.Serialize(original, options);
		decimal result = MessagePackSerializer.Deserialize<decimal>(bytes, options);

		result.ShouldBe(original);
	}

	[Fact]
	public void EndToEnd_NullableDecimalRoundTrip_WithCompositeResolver()
	{
		MessagePackSerializerOptions options = new(
			MessagePackFormatterFactory.Combine(FlexibleDecimalResolver.Instance, MessagePackFormatterFactory.Default));

		decimal? original = 99.9m;
		byte[] bytes = MessagePackSerializer.Serialize(original, options);
		decimal? result = MessagePackSerializer.Deserialize<decimal?>(bytes, options);

		result.ShouldBe(original);
	}

	[Fact]
	public void EndToEnd_NullableDecimalNull_WithCompositeResolver()
	{
		MessagePackSerializerOptions options = new(
			MessagePackFormatterFactory.Combine(FlexibleDecimalResolver.Instance, MessagePackFormatterFactory.Default));

		decimal? original = null;
		byte[] bytes = MessagePackSerializer.Serialize(original, options);
		decimal? result = MessagePackSerializer.Deserialize<decimal?>(bytes, options);

		result.ShouldBeNull();
	}
}
