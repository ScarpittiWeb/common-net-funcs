using CommonNetFuncs.FastMap;
using System.Collections;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace FastMap.Tests;

[SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters", Justification = "Theory methods take one parameter per data value")]
public sealed class FastMapperTests
{
	public sealed class SimpleSource
	{
		public required string StringProp { get; set; }

		public int IntProp { get; set; }

		public DateTime DateProp { get; set; }
	}

	public sealed class NullableSimpleSource
	{
		public required string? StringProp { get; set; }

		public int? IntProp { get; set; }

		public DateTime? DateProp { get; set; }
	}

	public sealed class SimpleDestination
	{
		public required string StringProp { get; set; }

		public int IntProp { get; set; }

		public DateTime DateProp { get; set; }
	}

	public sealed class NullableSimpleDestination
	{
		public required string? StringProp { get; set; }

		public int? IntProp { get; set; }

		public DateTime? DateProp { get; set; }
	}

	public sealed class ComplexSource
	{
		public required string Name { get; set; }

		public required List<string> StringList { get; set; }

		public required Dictionary<string, int> Dictionary { get; set; }

		public required SimpleSource NestedObject { get; set; }

		public required HashSet<int> NumberSet { get; set; }

		public required Queue<string> StringQueue { get; set; }

		public required Stack<double> DoubleStack { get; set; }
	}

	public sealed class NullableComplexSource
	{
		public required string? Name { get; set; }

		public required List<string>? StringList { get; set; }

		public required Dictionary<string, int>? Dictionary { get; set; }

		public required NullableSimpleSource? NestedObject { get; set; }

		public required HashSet<int>? NumberSet { get; set; }

		public required Queue<string>? StringQueue { get; set; }

		public required Stack<double>? DoubleStack { get; set; }
	}

	public sealed class ComplexDestination
	{
		public required string Name { get; set; }

		public required List<string> StringList { get; set; }

		public required Dictionary<string, int> Dictionary { get; set; }

		public required SimpleDestination NestedObject { get; set; }

		public required HashSet<int> NumberSet { get; set; }

		public required Queue<string> StringQueue { get; set; }

		public required Stack<double> DoubleStack { get; set; }
	}

	public sealed class NullableComplexDestination
	{
		public required string? Name { get; set; }

		public required List<string>? StringList { get; set; }

		public required Dictionary<string, int>? Dictionary { get; set; }

		public required NullableSimpleDestination? NestedObject { get; set; }

		public required HashSet<int>? NumberSet { get; set; }

		public required Queue<string>? StringQueue { get; set; }

		public required Stack<double>? DoubleStack { get; set; }
	}

	public sealed class ReadOnlyCollectionSource
	{
		public required IReadOnlyCollection<int> ReadOnlyNumbers { get; set; }

		public required IReadOnlyList<string> ReadOnlyStrings { get; set; }

		public required ReadOnlyCollection<DateTime> ReadOnlyDates { get; set; }
	}

	public sealed class ReadOnlyCollectionDest
	{
		public required List<int> ReadOnlyNumbers { get; set; }

		public required IReadOnlyList<string> ReadOnlyStrings { get; set; }

		public required ReadOnlyCollection<DateTime> ReadOnlyDates { get; set; }
	}

	public sealed class CustomCollection<T> : IEnumerable<T>
	{
		private readonly List<T> items = [];

		public void Add(T item)
		{
			items.Add(item);
		}

		public IEnumerator<T> GetEnumerator()
		{
			return items.GetEnumerator();
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return GetEnumerator();
		}
	}

	public sealed class CustomCollectionSource
	{
		public required CustomCollection<int> Numbers { get; set; }
	}

	public sealed class CustomCollectionDest
	{
		public required List<int> Numbers { get; set; }
	}

	public sealed class SourceWithMismatchedProperties
	{
		public required string Name { get; set; }

		public int Age { get; set; }

		public required string ExtraProperty { get; set; }
	}

	public sealed class DestWithMismatchedProperties
	{
		public required string Name { get; set; }

		public int Age { get; set; }

		public required string DifferentProperty { get; set; }
	}

	public sealed class DictionarySource
	{
		public required Dictionary<string, SimpleSource> ComplexDict { get; set; }
	}

	public sealed class DictionaryDest
	{
		public required Dictionary<string, SimpleDestination> ComplexDict { get; set; }
	}

	// Types used specifically for TryAdd cache tests to avoid polluting other tests
	public sealed class TryAddTestSource
	{
		public required string Value { get; set; }
	}

	public sealed class TryAddTestDest
	{
		public required string Value { get; set; }
	}

	[Theory]
	[InlineData(new[] { 1, 2, 3 }, new[] { 1, 2, 3 })]
	[InlineData(new int[] { }, new int[] { })]
	[InlineData(new[] { 1 }, new[] { 1 })]
	public void FasterMap_WithArrays_MapsCorrectly(int[] source, int[] expected)
	{
		// Act
		int[] result = source.FastMap<int[], int[]>();

		// Assert
		result.ShouldNotBeNull();
		result.ShouldBe(expected);
	}

	[Theory]
	[InlineData("Test1", 1, "2025-01-01")]
	[InlineData("", 0, "0001-01-01")]
	public void FasterMap_WithSimpleProperties_MapsCorrectly(string stringProp, int intProp, string dateProp)
	{
		// Arrange
#pragma warning disable S6580 // Use a format provider when parsing date and time.
		SimpleSource source = new()
		{
			StringProp = stringProp,
			IntProp = intProp,
			DateProp = DateTime.Parse(dateProp)
		};
#pragma warning restore S6580 // Use a format provider when parsing date and time.

		// Act
		SimpleDestination result = source.FastMap<SimpleSource, SimpleDestination>();

		// Assert
		result.ShouldNotBeNull();
		result.StringProp.ShouldBe(source.StringProp);
		result.IntProp.ShouldBe(source.IntProp);
		result.DateProp.ShouldBe(source.DateProp);
	}

	[Theory]
	[InlineData("Test1", new[] { "one", "two" }, "key1", 1, "Nested", 1, new[] { 1, 2 }, "first", 1.0)]
	[InlineData("", new string[] { }, "", 0, "", 0, new int[] { }, "", 0.0)]
	public void FasterMap_WithComplexProperties_MapsCorrectly(string name, string[] stringList, string dictKey, int dictValue,
			string nestedString, int nestedInt, int[] numberSet, string queueItem, double stackItem)
	{
		// Arrange
		ComplexSource source = new()
		{
			Name = name,
			StringList = stringList.ToList(),
			Dictionary = new() { [dictKey] = dictValue },
			NestedObject = new()
			{
				StringProp = nestedString,
				IntProp = nestedInt,
				DateProp = DateTime.Now
			},
			NumberSet = numberSet.ToHashSet(),
			StringQueue = new Queue<string>([queueItem]),
			DoubleStack = new Stack<double>([stackItem])
		};

		// Act
		ComplexDestination result = source.FastMap<ComplexSource, ComplexDestination>();

		// Assert
		result.ShouldNotBeNull();
		result.Name.ShouldBe(source.Name);
		result.StringList.ShouldBe(source.StringList);
		result.Dictionary.ShouldBe(source.Dictionary);
		result.NumberSet.ShouldBe(source.NumberSet);
		result.StringQueue.ShouldBe(source.StringQueue);
		result.DoubleStack.ShouldBe(source.DoubleStack);
		result.NestedObject.StringProp.ShouldBe(source.NestedObject.StringProp);
		result.NestedObject.IntProp.ShouldBe(source.NestedObject.IntProp);
		result.NestedObject.DateProp.ShouldBe(source.NestedObject.DateProp);
	}

	[Theory]
	[InlineData("Test1", new[] { "one", "two" }, "key1", 1, "Nested", 1, new[] { 1, 2 }, "first", 1.0)]
	[InlineData(null, null, null, null, null, null, null, null, null)]
	public void FasterMap_WithComplexNullableProperties_MapsCorrectly(string? name, string[]? stringList, string? dictKey, int? dictValue,
		string? nestedString, int? nestedInt, int[]? numberSet, string? queueItem, double? stackItem)
	{
		// Arrange
		NullableComplexSource source = new()
		{
			Name = name,
			StringList = stringList?.ToList(),
			Dictionary = dictKey == null || dictValue == null ? null : new() { [dictKey] = (int)dictValue },
			NestedObject = new()
			{
				StringProp = nestedString,
				IntProp = nestedInt,
				DateProp = nestedInt == null ? null : DateTime.Now
			},
			NumberSet = numberSet?.ToHashSet(),
			StringQueue = queueItem == null ? null : new Queue<string>([queueItem]),
			DoubleStack = stackItem == null ? null : new Stack<double>([(double)stackItem])
		};

		// Act
		NullableComplexDestination result = source.FastMap<NullableComplexSource, NullableComplexDestination>();

		// Assert
		result.ShouldNotBeNull();
		result.Name.ShouldBe(source.Name);
		result.StringList.ShouldBe(source.StringList);
		result.Dictionary.ShouldBe(source.Dictionary);
		result.NumberSet.ShouldBe(source.NumberSet);
		result.StringQueue.ShouldBe(source.StringQueue);
		result.DoubleStack.ShouldBe(source.DoubleStack);
		result.NestedObject?.StringProp.ShouldBe(source.NestedObject.StringProp);
		result.NestedObject?.IntProp.ShouldBe(source.NestedObject.IntProp);
		result.NestedObject?.DateProp.ShouldBe(source.NestedObject.DateProp);
	}

	[Theory]
	[InlineData(new[] { 1, 2, 3 }, new[] { "a", "b" })]
	[InlineData(new int[] { }, new string[] { })]
	public void FasterMap_WithReadOnlyCollections_MapsCorrectly(int[] numbers, string[] strings)
	{
		// Arrange
		ReadOnlyCollectionSource source = new()
		{
			ReadOnlyNumbers = numbers.ToList().AsReadOnly(),
			ReadOnlyStrings = strings.ToList().AsReadOnly(),
			ReadOnlyDates = new ReadOnlyCollection<DateTime>([DateTime.Now])
		};

		// Act
		ReadOnlyCollectionDest result = source.FastMap<ReadOnlyCollectionSource, ReadOnlyCollectionDest>();

		// Assert
		result.ShouldNotBeNull();
		result.ReadOnlyNumbers.ShouldBe(source.ReadOnlyNumbers);
		result.ReadOnlyStrings.ShouldBe(source.ReadOnlyStrings);
		result.ReadOnlyDates.ShouldBe(source.ReadOnlyDates);
	}

	[Theory]
	[InlineData(new[] { 1, 2, 3 })]
	[InlineData(new int[] { })]
	[InlineData(new[] { 1 })]
	public void FasterMap_WithCustomCollections_MapsCorrectly(int[] sourceData)
	{
		// Arrange
		CustomCollectionSource source = new()
		{
			Numbers = new CustomCollection<int>()
		};
		foreach (int item in sourceData)
		{
			source.Numbers.Add(item);
		}

		// Act
		CustomCollectionDest result = source.FastMap<CustomCollectionSource, CustomCollectionDest>();

		// Assert
		result.ShouldNotBeNull();
		result.Numbers.ShouldBe(sourceData);
	}

	[Theory]
	[InlineData(new[] { 1, 2, 3 })]
	[InlineData(new[] { 1 })]
	[InlineData(new int[] { })]
	public void FasterMap_BetweenDifferentCollectionTypes_MapsCorrectly(int[] sourceData)
	{
		// Arrange
		List<int> listSource = sourceData.ToList();
		HashSet<int> hashSetSource = sourceData.ToHashSet();

		// Act & Assert - Array to List
		List<int> listResult = sourceData.FastMap<int[], List<int>>();
		listResult.ShouldBe(sourceData);

		// Act & Assert - List to Array
		int[] arrayResult = listSource.FastMap<List<int>, int[]>();
		arrayResult.ShouldBe(listSource);

		// Act & Assert - HashSet to List
		List<int> listFromHashSet = hashSetSource.FastMap<HashSet<int>, List<int>>();
		listFromHashSet.ShouldBe(hashSetSource);
	}

	[Theory]
	[InlineData("Test", 30, "Extra")]
	[InlineData("", 0, "")]
	[InlineData("Name", 42, null)]
	public void FasterMap_WithMismatchedProperties_MapsMatchingPropertiesOnly(
			string name, int age, string? extraProperty)
	{
		// Arrange
		SourceWithMismatchedProperties source = new()
		{
			Name = name,
			Age = age,
			ExtraProperty = extraProperty ?? string.Empty
		};

		// Act
		DestWithMismatchedProperties result = source.FastMap<SourceWithMismatchedProperties, DestWithMismatchedProperties>();

		// Assert
		result.ShouldNotBeNull();
		result.Name.ShouldBe(source.Name);
		result.Age.ShouldBe(source.Age);
		result.DifferentProperty.ShouldBeNull();
	}

	[Theory]
	[InlineData("Test1", 1, "Test2", 2)]
	[InlineData("Empty", 0, null, null)]
	public void FasterMap_WithNestedDictionary_MapsCorrectly(string key1Str, int key1Int, string? key2Str, int? key2Int)
	{
		// Arrange
		Dictionary<string, SimpleSource> sourceDict = new();
		sourceDict["key1"] = new()
		{
			StringProp = key1Str,
			IntProp = key1Int,
			DateProp = DateTime.Now
		};

		if (key2Str != null)
		{
			sourceDict["key2"] = new()
			{
				StringProp = key2Str,
				IntProp = key2Int ?? default,
				DateProp = DateTime.Now.AddDays(1)
			};
		}

		DictionarySource source = new()
		{
			ComplexDict = sourceDict
		};

		// Act
		DictionaryDest result = source.FastMap<DictionarySource, DictionaryDest>();

		// Assert
		result.ShouldNotBeNull();
		result.ComplexDict.Count.ShouldBe(source.ComplexDict.Count);

		foreach ((string key, SimpleSource value) in source.ComplexDict)
		{
			result.ComplexDict.ContainsKey(key).ShouldBeTrue();
			result.ComplexDict[key].StringProp.ShouldBe(value.StringProp);
			result.ComplexDict[key].IntProp.ShouldBe(value.IntProp);
			result.ComplexDict[key].DateProp.ShouldBe(value.DateProp);
		}
	}

	[Fact]
	public void FasterMap_WhenSourceIsNull_ReturnsNull()
	{
		// Arrange
		SimpleSource? source = null;

		// Act
		SimpleDestination? result = source.FastMap<SimpleSource?, SimpleDestination>();

		// Assert
		result.ShouldBeNull();
	}

	[Fact]
	public void FasterMap_WithInvalidDictionaryMapping_ThrowsException()
	{
		// Arrange
		Dictionary<int, string> source = new() { [1] = "test" };

		// Act & Assert
		// FastMapper uses static generic class cache, so exception is wrapped in TypeInitializationException
		Exception? exception = Should.Throw<TypeInitializationException>(source.FastMap<Dictionary<int, string>, List<string>>);
		exception.InnerException.ShouldNotBeNull();
		exception.InnerException.ShouldBeOfType<ArgumentException>();
	}

	[Fact]
	public void FasterMap_WithMismatchedDictionaryKeyTypes_ThrowsException()
	{
		// Arrange
		Dictionary<int, string> source = new() { [1] = "test" };

		// Act & Assert
		// FastMapper uses static generic class cache, so exception is wrapped in TypeInitializationException
		Exception? exception = Should.Throw<TypeInitializationException>(source.FastMap<Dictionary<int, string>, Dictionary<string, string>>);
		exception.InnerException.ShouldNotBeNull();
		exception.InnerException.ShouldBeOfType<InvalidOperationException>();
	}

	[Theory]
	[InlineData("Test1", 1)]
	[InlineData("Test2", 2)]
	public void FasterMap_CacheIsReused_MapsConsistently(string stringProp, int intProp)
	{
		// Arrange
		SimpleSource source = new()
		{
			StringProp = stringProp,
			IntProp = intProp,
			DateProp = DateTime.Now
		};

		// Act - call multiple times to verify cached mapper works consistently
		SimpleDestination result1 = source.FastMap<SimpleSource, SimpleDestination>();
		SimpleDestination result2 = source.FastMap<SimpleSource, SimpleDestination>();
		SimpleDestination result3 = source.FastMap<SimpleSource, SimpleDestination>();

		// Assert
		result1.StringProp.ShouldBe(source.StringProp);
		result2.StringProp.ShouldBe(source.StringProp);
		result3.StringProp.ShouldBe(source.StringProp);
		result1.IntProp.ShouldBe(source.IntProp);
		result2.IntProp.ShouldBe(source.IntProp);
		result3.IntProp.ShouldBe(source.IntProp);
	}

	[Fact]
	public void FasterMap_WithListOfComplexObjects_MapsCorrectly()
	{
		// Arrange
		List<SimpleSource> source =
		[
			new() { StringProp = "A", IntProp = 1, DateProp = DateTime.Now },
			new() { StringProp = "B", IntProp = 2, DateProp = DateTime.Now.AddDays(1) },
			new() { StringProp = "C", IntProp = 3, DateProp = DateTime.Now.AddDays(2) }
		];

		// Act
		List<SimpleDestination> result = source.FastMap<List<SimpleSource>, List<SimpleDestination>>();

		// Assert
		result.ShouldNotBeNull();
		result.Count.ShouldBe(3);
		for (int i = 0; i < source.Count; i++)
		{
			result[i].StringProp.ShouldBe(source[i].StringProp);
			result[i].IntProp.ShouldBe(source[i].IntProp);
			result[i].DateProp.ShouldBe(source[i].DateProp);
		}
	}

	[Fact]
	public void FasterMap_WithArrayOfComplexObjects_MapsCorrectly()
	{
		// Arrange
		SimpleSource[] source =
		[
			new() { StringProp = "X", IntProp = 10, DateProp = DateTime.Now },
			new() { StringProp = "Y", IntProp = 20, DateProp = DateTime.Now.AddHours(1) }
		];

		// Act
		SimpleDestination[] result = source.FastMap<SimpleSource[], SimpleDestination[]>();

		// Assert
		result.ShouldNotBeNull();
		result.Length.ShouldBe(2);
		for (int i = 0; i < source.Length; i++)
		{
			result[i].StringProp.ShouldBe(source[i].StringProp);
			result[i].IntProp.ShouldBe(source[i].IntProp);
			result[i].DateProp.ShouldBe(source[i].DateProp);
		}
	}

	[Fact]
	public void FasterMap_WithEmptyList_ReturnsEmptyList()
	{
		// Arrange
		List<SimpleSource> source = [];

		// Act
		List<SimpleDestination> result = source.FastMap<List<SimpleSource>, List<SimpleDestination>>();

		// Assert
		result.ShouldNotBeNull();
		result.Count.ShouldBe(0);
	}

	[Fact]
	public void FasterMap_WithEmptyArray_ReturnsEmptyArray()
	{
		// Arrange
		SimpleSource[] source = [];

		// Act
		SimpleDestination[] result = source.FastMap<SimpleSource[], SimpleDestination[]>();

		// Assert
		result.ShouldNotBeNull();
		result.Length.ShouldBe(0);
	}

	[Fact]
	public void FasterMap_WithEmptyDictionary_ReturnsEmptyDictionary()
	{
		// Arrange
		Dictionary<string, int> source = [];

		// Act
		Dictionary<string, int> result = source.FastMap<Dictionary<string, int>, Dictionary<string, int>>();

		// Assert
		result.ShouldNotBeNull();
		result.Count.ShouldBe(0);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(25)]
	public void FasterMap_WithDictionaryOfMappedValues_MapsEntriesAndNullValues(int entries)
	{
		// Arrange
		Dictionary<string, SimpleSource> source = [];
		for (int i = 0; i < entries; i++)
		{
			source["k" + i] = i % 5 == 4 ? null! : new SimpleSource { StringProp = "s" + i, IntProp = i, DateProp = new DateTime(2026, 1, 1).AddDays(i) };
		}

		// Act
		Dictionary<string, SimpleDestination> result = source.FastMap<Dictionary<string, SimpleSource>, Dictionary<string, SimpleDestination>>();

		// Assert
		result.ShouldNotBeNull();
		result.Count.ShouldBe(entries);
		foreach ((string key, SimpleSource value) in source)
		{
			result.ContainsKey(key).ShouldBeTrue();
			if (value == null)
			{
				result[key].ShouldBeNull();
			}
			else
			{
				result[key].StringProp.ShouldBe(value.StringProp);
				result[key].IntProp.ShouldBe(value.IntProp);
				result[key].DateProp.ShouldBe(value.DateProp);
			}
		}
	}

	[Fact]
	public void FasterMap_WithNonDictionarySourceShape_MapsValues()
	{
		// Arrange
		SortedDictionary<string, SimpleSource> source = new()
		{
			["b"] = new() { StringProp = "B", IntProp = 2 },
			["a"] = null!,
			["c"] = new() { StringProp = "C", IntProp = 3 }
		};

		// Act
		Dictionary<string, SimpleDestination> result = source.FastMap<SortedDictionary<string, SimpleSource>, Dictionary<string, SimpleDestination>>();

		// Assert
		result.Count.ShouldBe(3);
		result["a"].ShouldBeNull();
		result["b"].StringProp.ShouldBe("B");
		result["b"].IntProp.ShouldBe(2);
		result["c"].StringProp.ShouldBe("C");
		result["c"].IntProp.ShouldBe(3);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("NonEmpty")]
	public void FasterMap_WithNullableStringProperty_MapsCorrectly(string? stringProp)
	{
		// Arrange
		NullableSimpleSource source = new()
		{
			StringProp = stringProp,
			IntProp = 42,
			DateProp = DateTime.Now
		};

		// Act
		NullableSimpleDestination result = source.FastMap<NullableSimpleSource, NullableSimpleDestination>();

		// Assert
		result.ShouldNotBeNull();
		result.StringProp.ShouldBe(source.StringProp);
		result.IntProp.ShouldBe(source.IntProp);
		result.DateProp.ShouldBe(source.DateProp);
	}

	[Theory]
	[InlineData(null)]
	[InlineData(0)]
	[InlineData(int.MaxValue)]
	[InlineData(int.MinValue)]
	public void FasterMap_WithNullableIntProperty_MapsCorrectly(int? intProp)
	{
		// Arrange
		NullableSimpleSource source = new()
		{
			StringProp = "Test",
			IntProp = intProp,
			DateProp = DateTime.Now
		};

		// Act
		NullableSimpleDestination result = source.FastMap<NullableSimpleSource, NullableSimpleDestination>();

		// Assert
		result.ShouldNotBeNull();
		result.IntProp.ShouldBe(source.IntProp);
	}

	#region CacheManager Tests

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void FasterMap_WithUseCacheParameter_MapsCorrectly(bool useCache)
	{
		// Arrange
		SimpleSource source = new()
		{
			StringProp = "CacheTest",
			IntProp = 42,
			DateProp = DateTime.Now
		};

		// Act
		SimpleDestination result = source.FastMap<SimpleSource, SimpleDestination>(useCache);

		// Assert
		result.ShouldNotBeNull();
		result.StringProp.ShouldBe(source.StringProp);
		result.IntProp.ShouldBe(source.IntProp);
		result.DateProp.ShouldBe(source.DateProp);
	}

	[Fact]
	public void FasterMap_WithUseCacheTrue_UsesManagedCache()
	{
		// Arrange
		FastMapper.CacheManager.ClearAllCaches();
		FastMapper.CacheManager.SetUseLimitedCache(false);

		SimpleSource source = new()
		{
			StringProp = "ManagedCacheTest",
			IntProp = 100,
			DateProp = DateTime.Now
		};

		// Act
		SimpleDestination result = source.FastMap<SimpleSource, SimpleDestination>(useCache: true);

		// Assert
		result.ShouldNotBeNull();
		result.StringProp.ShouldBe(source.StringProp);
		FastMapper.CacheManager.GetCache().Count.ShouldBeGreaterThan(0);
	}

	[Theory]
	[InlineData(5)]
	[InlineData(10)]
	[InlineData(100)]
	public void FastMapper_CacheManager_SetAndGetLimitedCacheSize_Works(int size)
	{
		// Act
		FastMapper.CacheManager.SetLimitedCacheSize(size);

		// Assert
		FastMapper.CacheManager.GetLimitedCacheSize().ShouldBe(size);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void FastMapper_CacheManager_SetAndGetUseLimitedCache_Works(bool useLimited)
	{
		// Act
		FastMapper.CacheManager.SetUseLimitedCache(useLimited);

		// Assert
		FastMapper.CacheManager.IsUsingLimitedCache().ShouldBe(useLimited);
	}

	[Fact]
	public void FastMapper_CacheManager_ClearAllCaches_RemovesAllEntries()
	{
		// Arrange
		FastMapper.CacheManager.SetUseLimitedCache(false);
		SimpleSource source = new() { StringProp = "A", IntProp = 1, DateProp = DateTime.Now };
		source.FastMap<SimpleSource, SimpleDestination>(useCache: true);
		FastMapper.CacheManager.GetCache().Count.ShouldBeGreaterThan(0);

		// Act
		FastMapper.CacheManager.ClearAllCaches();

		// Assert
		FastMapper.CacheManager.GetCache().Count.ShouldBe(0);
		FastMapper.CacheManager.GetLimitedCache().Count.ShouldBe(0);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void FastMapper_CacheManager_GetCacheAndLimitedCache_Work(bool useLimited)
	{
		// Arrange
		FastMapper.CacheManager.ClearAllCaches();
		FastMapper.CacheManager.SetUseLimitedCache(useLimited);
		FastMapper.CacheManager.SetLimitedCacheSize(10);
		SimpleSource source = new() { StringProp = "A", IntProp = 1, DateProp = DateTime.Now };

		// Act
		source.FastMap<SimpleSource, SimpleDestination>(useCache: true);

		// Assert
		if (useLimited)
		{
			FastMapper.CacheManager.GetLimitedCache().Count.ShouldBe(1);
			FastMapper.CacheManager.GetCache().Count.ShouldBe(0);
		}
		else
		{
			FastMapper.CacheManager.GetCache().Count.ShouldBe(1);
			FastMapper.CacheManager.GetLimitedCache().Count.ShouldBe(0);
		}
	}

	[Fact]
	public void FastMapper_CacheManager_TryAddCacheAndTryAddLimitedCache_Works()
	{
		// Arrange - use dedicated test types to avoid polluting other tests
		FastMapper.MapperCacheKey key = new(typeof(TryAddTestSource), typeof(TryAddTestDest));
		Func<TryAddTestSource, TryAddTestDest> del = static _ => new TryAddTestDest { Value = "X" };

		// Act & Assert - unlimited cache
		FastMapper.CacheManager.SetUseLimitedCache(false);
		FastMapper.CacheManager.ClearAllCaches();
		FastMapper.CacheManager.TryAddCache(key, del).ShouldBeTrue();
		FastMapper.CacheManager.GetCache().ContainsKey(key).ShouldBeTrue();

		// Act & Assert - limited cache
		FastMapper.CacheManager.SetUseLimitedCache(true);
		FastMapper.CacheManager.ClearAllCaches();
		FastMapper.CacheManager.TryAddLimitedCache(key, del).ShouldBeTrue();
		FastMapper.CacheManager.GetLimitedCache().ContainsKey(key).ShouldBeTrue();
	}

	[Fact]
	public void FastMapper_CacheManager_DuplicateTryAddCache_ReturnsFalse()
	{
		// Arrange - use dedicated test types to avoid polluting other tests
		FastMapper.MapperCacheKey key = new(typeof(TryAddTestSource), typeof(TryAddTestDest));
		Func<TryAddTestSource, TryAddTestDest> del = static _ => new TryAddTestDest { Value = "X" };

		// Act & Assert - unlimited cache
		FastMapper.CacheManager.SetUseLimitedCache(false);
		FastMapper.CacheManager.ClearAllCaches();
		FastMapper.CacheManager.TryAddCache(key, del).ShouldBeTrue();
		FastMapper.CacheManager.TryAddCache(key, del).ShouldBeFalse();

		// Act & Assert - limited cache
		FastMapper.CacheManager.SetUseLimitedCache(true);
		FastMapper.CacheManager.ClearAllCaches();
		FastMapper.CacheManager.TryAddLimitedCache(key, del).ShouldBeTrue();
		FastMapper.CacheManager.TryAddLimitedCache(key, del).ShouldBeFalse();
	}

	[Fact]
	public void FasterMap_WithUseCacheFalse_DoesNotAddToCache()
	{
		// Arrange
		FastMapper.CacheManager.ClearAllCaches();
		FastMapper.CacheManager.SetUseLimitedCache(false);

		SimpleSource source = new()
		{
			StringProp = "NoCacheTest",
			IntProp = 999,
			DateProp = DateTime.Now
		};

		int initialCacheCount = FastMapper.CacheManager.GetCache().Count;

		// Act
		SimpleDestination result = source.FastMap<SimpleSource, SimpleDestination>(useCache: false);

		// Assert
		result.ShouldNotBeNull();
		result.StringProp.ShouldBe(source.StringProp);
		// Cache count should remain the same when useCache is false
		FastMapper.CacheManager.GetCache().Count.ShouldBe(initialCacheCount);
	}

	[Fact]
	public void FastMapper_ClearCache_RemovesAllCachedMappers()
	{
		// Arrange
		FastMapper.CacheManager.ClearAllCaches();
		FastMapper.CacheManager.SetUseLimitedCache(false);
		SimpleSource source = new() { StringProp = "A", IntProp = 1, DateProp = DateTime.Now };
		source.FastMap<SimpleSource, SimpleDestination>(useCache: true);
		FastMapper.CacheManager.GetCache().Count.ShouldBeGreaterThan(0);

		// Act
		FastMapper.ClearCache();

		// Assert
		FastMapper.CacheManager.GetCache().Count.ShouldBe(0);
		FastMapper.CacheManager.GetLimitedCache().Count.ShouldBe(0);
	}

	#endregion

	#region Collection Type Branch Coverage Tests

	// Test classes for HashSet mapping
	public sealed class HashSetSource
	{
		public required HashSet<int> Numbers { get; set; }
	}

	public sealed class HashSetDest
	{
		public required HashSet<int> Numbers { get; set; }
	}

	// Test classes for Queue/Stack mapping to non-standard types
	public sealed class QueueSource
	{
		public required Queue<string> Items { get; set; }
	}

	public sealed class QueueDest
	{
		public required List<string> Items { get; set; }
	}

	public sealed class StackSource
	{
		public required Stack<double> Values { get; set; }
	}

	public sealed class StackDest
	{
		public required List<double> Values { get; set; }
	}

	// Test classes for different element types to HashSet (complex objects)
	public sealed class SimpleSourceListWrapper
	{
		public required List<SimpleSource> Items { get; set; }
	}

	public sealed class SimpleDestHashSetWrapper
	{
		public required HashSet<SimpleDestination> Items { get; set; }
	}

	// Test classes for same element type to Queue - REMOVED: FastMapper doesn't support Queue as destination
	// Lines 298-299 appear to be unreachable for working scenarios

	// Test classes for incompatible property types
	public sealed class IncompatibleSource
	{
		public required string Name { get; set; }
		public int Value { get; set; }
		public DateTime Timestamp { get; set; }  // Incompatible with dest
	}

	public sealed class IncompatibleDest
	{
		public required string Name { get; set; }
		public int Value { get; set; }
		public required List<string> Timestamp { get; set; }  // Incompatible with source
	}

	[Fact]
	public void FasterMap_HashSetToHashSet_SameType_MapsCorrectly()
	{
		// Arrange
		HashSetSource source = new()
		{
			Numbers = [1, 2, 3, 4, 5]
		};

		// Act
		HashSetDest result = source.FastMap<HashSetSource, HashSetDest>();

		// Assert
		result.ShouldNotBeNull();
		result.Numbers.ShouldBe(source.Numbers);
	}

	[Fact]
	public void FasterMap_QueueToList_SameElementType_MapsCorrectly()
	{
		// Arrange
		QueueSource source = new()
		{
			Items = new Queue<string>(["first", "second", "third"])
		};

		// Act
		QueueDest result = source.FastMap<QueueSource, QueueDest>();

		// Assert
		result.ShouldNotBeNull();
		result.Items.ShouldBe(source.Items);
	}

	[Fact]
	public void FasterMap_StackToList_SameElementType_MapsCorrectly()
	{
		// Arrange
		StackSource source = new()
		{
			Values = new Stack<double>([1.1, 2.2, 3.3])
		};

		// Act
		StackDest result = source.FastMap<StackSource, StackDest>();

		// Assert
		result.ShouldNotBeNull();
		result.Values.ShouldBe(source.Values);
	}

	[Fact]
	public void FasterMap_ListToHashSet_DifferentElementTypes_MapsCorrectly()
	{
		// Arrange - complex object type conversion in collections
		SimpleSourceListWrapper source = new()
		{
			Items =
			[
				new() { StringProp = "A", IntProp = 1, DateProp = DateTime.Now },
				new() { StringProp = "B", IntProp = 2, DateProp = DateTime.Now },
				new() { StringProp = "C", IntProp = 3, DateProp = DateTime.Now }
			]
		};

		// Act
		SimpleDestHashSetWrapper result = source.FastMap<SimpleSourceListWrapper, SimpleDestHashSetWrapper>();

		// Assert
		result.ShouldNotBeNull();
		result.Items.Count.ShouldBe(3);
		SimpleDestination[] resultArray = [.. result.Items];
		resultArray[0].StringProp.ShouldBe(source.Items[0].StringProp);
		resultArray[0].IntProp.ShouldBe(source.Items[0].IntProp);
	}

	[Fact]
	public void FasterMap_WithIncompatiblePropertyTypes_SkipsIncompatibleProperties()
	{
		// Arrange
		IncompatibleSource source = new()
		{
			Name = "Test",
			Value = 42,
			Timestamp = DateTime.Now
		};

		// Act
		IncompatibleDest result = source.FastMap<IncompatibleSource, IncompatibleDest>();

		// Assert
		result.ShouldNotBeNull();
		result.Name.ShouldBe(source.Name);
		result.Value.ShouldBe(source.Value);
		// Timestamp should be in default state (empty required list - will cause initialization)
		result.Timestamp.ShouldBeNull();  // Incompatible type was skipped
	}

	#endregion

	#region Dead Code Branch Investigation

	// Tests to investigate if lines 291-294, 298-299, 343, 346-347 are truly unreachable

	[Fact]
	public void FasterMap_WithNullSourceAndNoCaching_ReturnsDefault()
	{
		// Arrange
		SimpleSource? source = null;

		// Act
		SimpleDestination? result = source!.FastMap<SimpleSource, SimpleDestination>(useCache: false);

		// Assert
		result.ShouldBeNull();
	}

	[Fact]
	public void FasterMap_HashSetToHashSet_TopLevel_MapsCorrectly()
	{
		// Arrange - Tests lines 291-294 (HashSet branch in CreateSameTypeCollectionCopy)
		HashSet<int> source = [1, 2, 3, 4, 5];

		// Act
		HashSet<int> result = source.FastMap<HashSet<int>, HashSet<int>>();

		// Assert
		result.ShouldNotBeNull();
		result.ShouldBe(source);
	}

	// Note: Lines 298-299, 343, 346-347 are covered by existing tests during expression tree construction,
	// but produce invalid expressions for Queue<TNumber>/Stack<TNumber> destinations (which lack IEnumerable<TNumber> constructors).
	// These lines execute correctly and return ToList expressions, but lambda compilation fails at line 154.
	// This is expected behavior - FastMapper intentionally does not support Queue/Stack as destination types.

	#endregion
}

public sealed class FastMapperBehaviorTests
{
	public sealed class NestedSource
	{
		public NestedValueSource? Nested { get; set; }
	}

	public sealed class NestedDestination
	{
		public NestedValueDestination? Nested { get; set; }
	}

	public sealed class NestedValueSource
	{
		public string? Name { get; set; }
		public int Number { get; set; }
	}

	public sealed class NestedValueDestination
	{
		public string? Name { get; set; }
		public int Number { get; set; }
	}

	public sealed class CollectionPropertySource
	{
		public List<CollectionValueSource>? Items { get; set; }
	}

	public sealed class CollectionPropertyDestination
	{
		public List<CollectionValueDestination>? Items { get; set; }
	}

	public sealed class ValueCollectionPropertySource
	{
		public IntEnumerableStruct Values { get; set; }
	}

	public sealed class ValueCollectionPropertyDestination
	{
		public List<int> Values { get; set; } = [];
	}

	public sealed class DictionaryPropertySource
	{
		public Dictionary<string, CollectionValueSource>? Values { get; set; }
	}

	public sealed class DictionaryPropertyDestination
	{
		public Dictionary<string, CollectionValueDestination>? Values { get; set; }
	}

	public sealed class ValueDictionaryPropertySource
	{
		public DictionaryStruct<string, CollectionValueSource> Values { get; set; }
	}

	public sealed class ValueDictionaryPropertyDestination
	{
		public Dictionary<string, CollectionValueDestination> Values { get; set; } = [];
	}

	public sealed class CollectionValueSource
	{
		public int Value { get; set; }
	}

	public sealed class CollectionValueDestination
	{
		public int Value { get; set; }
	}

	public struct StructSource
	{
		public int Value { get; set; }
	}

	public struct StructDestination
	{
		public int Value { get; set; }
	}

	public sealed class NonGenericIntEnumerable(params int[] values) : IEnumerable<int>
	{
		public IEnumerator<int> GetEnumerator()
		{
			return ((IEnumerable<int>)values).GetEnumerator();
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return GetEnumerator();
		}
	}

	public readonly struct IntEnumerableStruct(params int[] values) : IEnumerable<int>
	{
		private readonly int[] values = values;

		public IEnumerator<int> GetEnumerator()
		{
			return ((IEnumerable<int>)values).GetEnumerator();
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return GetEnumerator();
		}
	}

	public readonly struct DictionaryStruct<TKey, TValue>(Dictionary<TKey, TValue> values) : IDictionary<TKey, TValue>, IDictionary
		where TKey : notnull
	{
		private readonly Dictionary<TKey, TValue> values = values;

		public readonly TValue this[TKey key]
		{
			get => values[key];
			set => values[key] = value;
		}

		public readonly ICollection<TKey> Keys => values.Keys;
		public readonly ICollection<TValue> Values => values.Values;
		public readonly int Count => values.Count;
		public readonly bool IsReadOnly => false;

		public readonly void Add(TKey key, TValue value) => values.Add(key, value);
		public readonly bool ContainsKey(TKey key) => values.ContainsKey(key);
		public readonly bool Remove(TKey key) => values.Remove(key);
		public readonly bool TryGetValue(TKey key, out TValue value) => values.TryGetValue(key, out value!);
		public readonly void Add(KeyValuePair<TKey, TValue> item) => ((ICollection<KeyValuePair<TKey, TValue>>)values).Add(item);
		public readonly void Clear() => values.Clear();
		public readonly bool Contains(KeyValuePair<TKey, TValue> item) => ((ICollection<KeyValuePair<TKey, TValue>>)values).Contains(item);
		public readonly void CopyTo(KeyValuePair<TKey, TValue>[] array, int arrayIndex) => ((ICollection<KeyValuePair<TKey, TValue>>)values).CopyTo(array, arrayIndex);
		public readonly bool Remove(KeyValuePair<TKey, TValue> item) => ((ICollection<KeyValuePair<TKey, TValue>>)values).Remove(item);
		public readonly IEnumerator<KeyValuePair<TKey, TValue>> GetEnumerator() => values.GetEnumerator();
		readonly IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

		readonly object? IDictionary.this[object key]
		{
			get => ((IDictionary)values)[key];
			set => ((IDictionary)values)[key] = value;
		}

		readonly ICollection IDictionary.Keys => ((IDictionary)values).Keys;
		readonly ICollection IDictionary.Values => ((IDictionary)values).Values;
		readonly bool IDictionary.IsFixedSize => false;
		readonly bool ICollection.IsSynchronized => false;
		readonly object ICollection.SyncRoot => ((ICollection)values).SyncRoot;

		readonly bool IDictionary.Contains(object key) => ((IDictionary)values).Contains(key);
		readonly void IDictionary.Add(object key, object? value) => ((IDictionary)values).Add(key, value);
		readonly IDictionaryEnumerator IDictionary.GetEnumerator() => ((IDictionary)values).GetEnumerator();
		readonly void IDictionary.Remove(object key) => ((IDictionary)values).Remove(key);
		readonly void ICollection.CopyTo(Array array, int index) => ((ICollection)values).CopyTo(array, index);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void FastMap_NestedReferenceProperty_PreservesNullAndValues(bool includeNested)
	{
		NestedSource source = new()
		{
			Nested = includeNested ? new NestedValueSource { Name = "value", Number = 42 } : null
		};

		NestedDestination result = source.FastMap<NestedSource, NestedDestination>();

		if (includeNested)
		{
			result.Nested.ShouldNotBeNull();
			result.Nested.Name.ShouldBe("value");
			result.Nested.Number.ShouldBe(42);
		}
		else
		{
			result.Nested.ShouldBeNull();
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void FastMap_NestedCollectionProperty_PreservesNullAndMapsValues(bool includeItems)
	{
		CollectionPropertySource source = new()
		{
			Items = includeItems ? [new() { Value = 7 }, new() { Value = 9 }] : null
		};

		CollectionPropertyDestination result = source.FastMap<CollectionPropertySource, CollectionPropertyDestination>();

		if (includeItems)
		{
			result.Items.ShouldNotBeNull();
			result.Items.Select(static x => x.Value).ShouldBe([7, 9]);
		}
		else
		{
			result.Items.ShouldBeNull();
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void FastMap_NestedDictionaryProperty_PreservesNullAndMapsValues(bool includeValues)
	{
		DictionaryPropertySource source = new()
		{
			Values = includeValues ? new() { ["first"] = new() { Value = 11 } } : null
		};

		DictionaryPropertyDestination result = source.FastMap<DictionaryPropertySource, DictionaryPropertyDestination>();

		if (includeValues)
		{
			result.Values.ShouldNotBeNull();
			result.Values.Count.ShouldBe(1);
			result.Values["first"].Value.ShouldBe(11);
		}
		else
		{
			result.Values.ShouldBeNull();
		}
	}

	[Fact]
	public void FastMap_ArrayToGenericInterface_UsesListFallback()
	{
		int[] source = [3, 5, 8];

		ICollection<int> result = source.FastMap<int[], ICollection<int>>();

		result.ShouldBeOfType<List<int>>();
		result.ShouldBe([3, 5, 8]);
	}

	[Fact]
	public void FastMap_ArrayToNonGenericCollectionInterface_UsesObjectElementFallback()
	{
		object[] source = ["first", 4];

		IList result = source.FastMap<object[], IList>();

		result.ShouldBeOfType<List<object>>();
		result.Cast<object>().ShouldBe(source);
	}

	[Fact]
	public void FastMap_MappedArrayToGenericInterface_UsesListFallback()
	{
		CollectionValueSource[] source = [new() { Value = 2 }, new() { Value = 6 }];

		ICollection<CollectionValueDestination> result = source.FastMap<CollectionValueSource[], ICollection<CollectionValueDestination>>();

		result.ShouldBeOfType<List<CollectionValueDestination>>();
		result.Select(static x => x.Value).ShouldBe([2, 6]);
	}

	[Fact]
	public void FastMap_MappedArrayToNonGenericCollectionInterface_UsesObjectDestination()
	{
		CollectionValueSource[] source = [new() { Value = 13 }, new() { Value = 21 }];

		IList result = source.FastMap<CollectionValueSource[], IList>();

		result.ShouldBeOfType<List<object>>();
		result.Count.ShouldBe(2);
		result.Cast<object>().ShouldAllBe(static x => x.GetType() == typeof(object));
	}

	[Fact]
	public void FastMap_NonGenericCollectionClass_DiscoversGenericEnumerableElementType()
	{
		NonGenericIntEnumerable source = new(1, 4, 9);

		ICollection<int> result = source.FastMap<NonGenericIntEnumerable, ICollection<int>>();

		result.ShouldBe([1, 4, 9]);
	}

	[Fact]
	public void FastMap_ValueTypeCollectionProperty_ReportsUnsupportedExpression()
	{
		ValueCollectionPropertySource source = new()
		{
			Values = new(2, 5, 11)
		};

		Exception exception = Should.Throw<TypeInitializationException>(source.FastMap<ValueCollectionPropertySource, ValueCollectionPropertyDestination>);

		exception.InnerException.ShouldBeOfType<ArgumentException>().ParamName.ShouldBe("arguments[0]");
	}

	[Fact]
	public void FastMap_SortedDictionaryWithStructValues_MapsWithoutReferenceNullCheck()
	{
		SortedDictionary<string, StructSource> source = new()
		{
			["a"] = new() { Value = 17 },
			["b"] = new() { Value = 23 }
		};

		Dictionary<string, StructDestination> result = source.FastMap<SortedDictionary<string, StructSource>, Dictionary<string, StructDestination>>();

		result.Count.ShouldBe(2);
		result["a"].Value.ShouldBe(17);
		result["b"].Value.ShouldBe(23);
	}

	[Fact]
	public void FastMap_DictionaryWithStructValues_UsesOptimizedMappingWithoutReferenceNullCheck()
	{
		Dictionary<string, StructSource> source = new()
		{
			["key"] = new() { Value = 31 }
		};

		Dictionary<string, StructDestination> result = source.FastMap<Dictionary<string, StructSource>, Dictionary<string, StructDestination>>();

		result["key"].Value.ShouldBe(31);
	}

	[Fact]
	public void FastMap_ValueTypeDictionaryProperty_MapsWithoutNullCheck()
	{
		ValueDictionaryPropertySource source = new()
		{
			Values = new(new Dictionary<string, CollectionValueSource>
			{
				["key"] = new() { Value = 31 }
			})
		};

		ValueDictionaryPropertyDestination result = source.FastMap<ValueDictionaryPropertySource, ValueDictionaryPropertyDestination>();

		result.Values.ShouldHaveSingleItem();
		result.Values["key"].Value.ShouldBe(31);
	}

	[Fact]
	public void MapperCacheKey_EqualsAndOperators_CompareBothTypeComponents()
	{
		FastMapper.MapperCacheKey key = new(typeof(NestedSource), typeof(NestedDestination));
		FastMapper.MapperCacheKey equal = new(typeof(NestedSource), typeof(NestedDestination));
		FastMapper.MapperCacheKey differentSource = new(typeof(CollectionPropertySource), typeof(NestedDestination));
		FastMapper.MapperCacheKey differentDestination = new(typeof(NestedSource), typeof(CollectionPropertyDestination));

		key.Equals(equal).ShouldBeTrue();
		key.Equals(differentSource).ShouldBeFalse();
		key.Equals(differentDestination).ShouldBeFalse();
		(key == equal).ShouldBeTrue();
		(key != differentSource).ShouldBeTrue();
		(key == differentDestination).ShouldBeFalse();
		(key != equal).ShouldBeFalse();
		key.GetHashCode().ShouldBe(equal.GetHashCode());
	}

	[Fact]
	public void MapperCacheKey_ObjectEquals_HandlesMatchingAndNonMatchingObjects()
	{
		FastMapper.MapperCacheKey key = new(typeof(NestedSource), typeof(NestedDestination));
		object boxedEqual = new FastMapper.MapperCacheKey(typeof(NestedSource), typeof(NestedDestination));
		object boxedDifferent = new FastMapper.MapperCacheKey(typeof(NestedSource), typeof(CollectionPropertyDestination));

		key.Equals(boxedEqual).ShouldBeTrue();
		key.Equals(boxedDifferent).ShouldBeFalse();
		key.Equals(null).ShouldBeFalse();
		key.Equals("not-a-cache-key").ShouldBeFalse();
	}

}
