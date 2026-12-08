using MessagePack;
using System.Globalization;

namespace CommonNetFuncs.Web.Api.MsgPack;

#pragma warning disable MsgPack104 // These decimal formatters intentionally define their own string wire form.

public sealed class DecimalFormatter
{
	public static readonly DecimalFormatter Instance = new();
	private static readonly MessagePackSerializerOptions Options = new(MessagePackFormatterFactory.Combine(DecimalFormatterFactory.Instance, MessagePackFormatterFactory.Default));

	private DecimalFormatter() { }

	public static void Serialize(ref MessagePackWriter writer, decimal value, MessagePackSerializerOptions _) => writer.Serialize(value, Options);

	public static decimal Deserialize(ref MessagePackReader reader, MessagePackSerializerOptions _) => reader.Deserialize<decimal>(Options);
}

/// <summary>
/// MessagePack formatter for <see cref="decimal"/> that accepts both the standard string encoding used by C# (<see cref="MessagePack.Formatters.DecimalFormatter"/>) and the numeric (integer / float) encodings sent by JavaScript clients — msgpackr always encodes
/// JS <c>number</c> values as ints or floats, never as strings.
/// </summary>
public sealed partial class DecimalFormatter<TWriteBuffer, TReadBuffer> : IMessagePackFormatter<TWriteBuffer, TReadBuffer, decimal>
{
	public void Initialize(MessagePackFormatterResolver resolver) { }

	public void Serialize(ref TWriteBuffer buffer, ref SerializeState state, decimal value)
	{
		Span<byte> utf8 = stackalloc byte[31];
		if (!value.TryFormat(utf8, out int written, provider: CultureInfo.InvariantCulture))
		{
			throw new InvalidOperationException("The formatted decimal did not fit in the buffer.");
		}

		buffer.WriteString(utf8[..written]);
	}

	public void Deserialize(ref TReadBuffer buffer, ref DeserializeState state, ref decimal value)
	{
		MessagePackType type = buffer.TryPeek(out byte code) ? MessagePackCode.ToMessagePackType(code) : throw new MessagePackSerializationException("Cannot deserialize decimal from an empty buffer.");
		if (type == MessagePackType.Float)
		{
			value = DoubleToDecimal(buffer.ReadDouble());
			return;
		}

		if (type == MessagePackType.Integer)
		{
			value = buffer.ReadInt64();
			return;
		}
		value = decimal.Parse(buffer.ReadString()!, CultureInfo.InvariantCulture);
	}

	// .NET 11 made (decimal)double exact (2.71 -> 2.7099999999999999644728632120m); parse the shortest round-trip text instead to match what the client sent.
	internal static decimal DoubleToDecimal(double value)
	{
		Span<char> text = stackalloc char[32];
		if (!value.TryFormat(text, out int written, "R", CultureInfo.InvariantCulture))
		{
			throw new InvalidOperationException("The formatted double did not fit in the buffer.");
		}

		return decimal.Parse(text[..written], NumberStyles.Float, CultureInfo.InvariantCulture);
	}
}

public sealed class NullableDecimalFormatter
{
	public static readonly NullableDecimalFormatter Instance = new();
	private static readonly MessagePackSerializerOptions Options = new(MessagePackFormatterFactory.Combine(DecimalFormatterFactory.Instance, MessagePackFormatterFactory.Default));

	private NullableDecimalFormatter() { }

	public static void Serialize(ref MessagePackWriter writer, decimal? value, MessagePackSerializerOptions options)
		=> writer.Serialize(value, Options);

	public static decimal? Deserialize(ref MessagePackReader reader, MessagePackSerializerOptions options)
		=> reader.Deserialize<decimal?>(Options);
}

/// <summary>
/// MessagePack formatter for <see cref="Nullable{T}">decimal?</see> that accepts both the
/// standard string encoding used by C# and numeric encodings sent by JavaScript clients.
/// </summary>
public sealed partial class NullableDecimalFormatter<TWriteBuffer, TReadBuffer> : IMessagePackFormatter<TWriteBuffer, TReadBuffer, decimal?>
{
	public void Initialize(MessagePackFormatterResolver resolver) { }

	public void Serialize(ref TWriteBuffer buffer, ref SerializeState state, decimal? value)
	{
		if (value is null)
		{
			buffer.WriteNil();
			return;
		}

		Span<byte> utf8 = stackalloc byte[31];
		if (!value.Value.TryFormat(utf8, out int written, provider: CultureInfo.InvariantCulture))
		{
			throw new InvalidOperationException("The formatted decimal did not fit in the buffer.");
		}

		buffer.WriteString(utf8[..written]);
	}

	public void Deserialize(ref TReadBuffer buffer, ref DeserializeState state, ref decimal? value)
	{
		if (buffer.TryReadNil())
		{
			value = null;
			return;
		}

		MessagePackType type = buffer.TryPeek(out byte code) ? MessagePackCode.ToMessagePackType(code) : throw new MessagePackSerializationException("Cannot deserialize decimal from an empty buffer.");
		if (type == MessagePackType.Float)
		{
			value = DecimalFormatter<TWriteBuffer, TReadBuffer>.DoubleToDecimal(buffer.ReadDouble());
			return;
		}

		if (type == MessagePackType.Integer)
		{
			value = buffer.ReadInt64();
			return;
		}
		value = decimal.Parse(buffer.ReadString()!, CultureInfo.InvariantCulture);
	}
}

/// <summary>
/// Resolver that intercepts <c>decimal</c> and <c>decimal?</c> requests and returns
/// <see cref="DecimalFormatter"/> / <see cref="NullableDecimalFormatter"/>
/// instead of the standard <see cref="MessagePack.Formatters.DecimalFormatter"/> (which rejects numeric msgpack codes).
/// Combine this factory before <see cref="MessagePackFormatterFactory.Default"/>.
/// </summary>
public sealed partial class DecimalFormatterFactory : MessagePackFormatterFactory
{
	public static readonly DecimalFormatterFactory Instance = new();
	private DecimalFormatterFactory() { }

	public override object? CreateFormatter<TWriteBuffer, TReadBuffer>(Type type)
	{
		if (type == typeof(decimal))
		{
			return new DecimalFormatter<TWriteBuffer, TReadBuffer>();
		}
		if (type == typeof(decimal?))
		{
			return new NullableDecimalFormatter<TWriteBuffer, TReadBuffer>();
		}
		return null;
	}
}

#pragma warning restore MsgPack104
