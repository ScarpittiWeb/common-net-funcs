#if NETSTANDARD2_1
namespace CommonNetFuncs.Excel.Npoi.Internal;

/// <summary>
/// Shim for <see cref="Enumerable.MinBy{TSource, TKey}(IEnumerable{TSource}, Func{TSource, TKey})"/> (not available on netstandard2.1).
/// </summary>
internal static class LinqCompat
{
	public static TSource? MinBy<TSource>(this IEnumerable<TSource> source, Func<TSource, double> keySelector)
	{
		bool hasValue = false;
		TSource? minItem = default;
		double minKey = default;
		foreach (TSource item in source)
		{
			double key = keySelector(item);
			if (!hasValue || key < minKey)
			{
				hasValue = true;
				minItem = item;
				minKey = key;
			}
		}
		return minItem;
	}
}
#endif
