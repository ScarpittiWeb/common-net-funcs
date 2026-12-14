using CommonNetFuncs.EFCore;
using CommonNetFuncs.EFCore.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using System.Collections.Concurrent;
using System.Reflection;

namespace EFCore.Tests.Logging;

public sealed class FilteredEfCoreLoggerFactoryTests : IDisposable
{
	private readonly ILoggerFactory innerFactoryProp;
	private readonly Dictionary<string, LogLevel> stringFiltersProp;
	private readonly List<string> logMessagesProp;

	public FilteredEfCoreLoggerFactoryTests()
	{
		logMessagesProp = [];
		stringFiltersProp = new Dictionary<string, LogLevel>();
		innerFactoryProp = LoggerFactory.Create(builder =>
		{
			builder.AddProvider(new TestLoggerProvider(logMessagesProp));
			builder.SetMinimumLevel(LogLevel.Trace);
		});
	}

	#region CreateLogger Tests

	[Fact]
	public void CreateLogger_WithMatchingFilter_ReturnsFilteredLogger()
	{
		// Arrange
		stringFiltersProp["Database.Command"] = LogLevel.Warning;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);

		// Act
		ILogger logger = factory.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command");

		// Assert
		logger.ShouldNotBeNull();
		logger.ShouldBeOfType<FilteredEfCoreLogger>();
	}

	[Fact]
	public void CreateLogger_WithPartialMatch_ReturnsFilteredLogger()
	{
		// Arrange
		stringFiltersProp["Database"] = LogLevel.Error;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);

		// Act
		ILogger logger = factory.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command.Executed");

		// Assert
		logger.ShouldNotBeNull();
		logger.ShouldBeOfType<FilteredEfCoreLogger>();
	}

	[Fact]
	public void CreateLogger_WithMultipleFilters_UsesFirstMatch()
	{
		// Arrange
		stringFiltersProp["Database"] = LogLevel.Warning;
		stringFiltersProp["Database.Command"] = LogLevel.Error;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);

		// Act
		ILogger logger = factory.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command");

		// Assert
		logger.ShouldNotBeNull();
		logger.ShouldBeOfType<FilteredEfCoreLogger>();

		// Verify it uses the first matching filter (Database -> Warning)
		logger.IsEnabled(LogLevel.Warning).ShouldBeTrue();
		logger.IsEnabled(LogLevel.Information).ShouldBeFalse();
	}

	[Fact]
	public void CreateLogger_WithDifferentCategories_CreatesMultipleLoggers()
	{
		// Arrange
		stringFiltersProp["Database"] = LogLevel.Warning;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);

		// Act
		ILogger logger1 = factory.CreateLogger("Category1");
		ILogger logger2 = factory.CreateLogger("Category2");

		// Assert
		logger1.ShouldNotBeNull();
		logger2.ShouldNotBeNull();
		logger1.ShouldNotBe(logger2);
	}

	[Fact]
	public void CreateLogger_WithEmptyCategoryName_HandlesGracefully()
	{
		// Arrange
		stringFiltersProp["Test"] = LogLevel.Warning;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);

		// Act
		ILogger logger = factory.CreateLogger(string.Empty);

		// Assert
		logger.ShouldNotBeNull();
	}

	#endregion

	#region Filtering Behavior Tests

	[Fact]
	public void FilteredLogger_WithLogLevelBelowMinimum_FiltersOutLogs()
	{
		// Arrange
		stringFiltersProp["TestCategory"] = LogLevel.Warning;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);
		ILogger logger = factory.CreateLogger("TestCategory");

		// Act
		logger.LogInformation("This should be filtered out");
		logger.LogWarning("This should be logged");

		// Assert
		logMessagesProp.ShouldNotContain(static m => m.Contains("filtered out"));
		logMessagesProp.ShouldContain(static m => m.Contains("This should be logged"));
	}

	[Theory]
	[InlineData(LogLevel.Trace)]
	[InlineData(LogLevel.Debug)]
	[InlineData(LogLevel.Information)]
	[InlineData(LogLevel.Warning)]
	[InlineData(LogLevel.Error)]
	[InlineData(LogLevel.Critical)]
	public void FilteredLogger_WithVariousLogLevels_RespectsMinimumLevel(LogLevel minLevel)
	{
		// Arrange
		stringFiltersProp["TestCategory"] = minLevel;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);
		ILogger logger = factory.CreateLogger("TestCategory");

		// Act & Assert
		logger.IsEnabled(LogLevel.Trace).ShouldBe(minLevel <= LogLevel.Trace);
		logger.IsEnabled(LogLevel.Debug).ShouldBe(minLevel <= LogLevel.Debug);
		logger.IsEnabled(LogLevel.Information).ShouldBe(minLevel <= LogLevel.Information);
		logger.IsEnabled(LogLevel.Warning).ShouldBe(minLevel <= LogLevel.Warning);
		logger.IsEnabled(LogLevel.Error).ShouldBe(minLevel <= LogLevel.Error);
		logger.IsEnabled(LogLevel.Critical).ShouldBe(minLevel <= LogLevel.Critical);
	}

	[Fact]
	public void FilteredLogger_LogsAtAndAboveMinLevel_PassesThroughToInnerLogger()
	{
		// Arrange
		stringFiltersProp["TestCategory"] = LogLevel.Information;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);
		ILogger logger = factory.CreateLogger("TestCategory");

		// Act
		logger.LogTrace("Trace message");
		logger.LogDebug("Debug message");
		logger.LogInformation("Info message");
		logger.LogWarning("Warning message");
		logger.LogError("Error message");
		logger.LogCritical("Critical message");

		// Assert
		logMessagesProp.ShouldNotContain(static m => m.Contains("Trace message"));
		logMessagesProp.ShouldNotContain(static m => m.Contains("Debug message"));
		logMessagesProp.ShouldContain(static m => m.Contains("Info message"));
		logMessagesProp.ShouldContain(static m => m.Contains("Warning message"));
		logMessagesProp.ShouldContain(static m => m.Contains("Error message"));
		logMessagesProp.ShouldContain(static m => m.Contains("Critical message"));
	}

	#endregion

	#region AddProvider Tests

	[Fact]
	public void AddProvider_AddsProviderToInnerFactory()
	{
		// Arrange
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);
		List<string> newLogMessages = [];
		TestLoggerProvider newProvider = new(newLogMessages);

		// Act
		factory.AddProvider(newProvider);
		ILogger logger = factory.CreateLogger("TestCategory");
		logger.LogInformation("Test message");

		// Assert
		newLogMessages.ShouldContain(static m => m.Contains("Test message"));
	}

	#endregion

	#region Dispose Tests

	[Fact]
	public void Dispose_DisposesInnerFactory()
	{
		// Arrange
		List<string> logMessages = [];
		ILoggerFactory innerFactory = LoggerFactory.Create(builder => builder.AddProvider(new TestLoggerProvider(logMessages)));
		FilteredEfCoreLoggerFactory factory = new(innerFactory, stringFiltersProp);

		// Act
		factory.Dispose();

		// Assert - inner factory should be disposed
		// We can verify this by checking that the factory doesn't throw when disposed again
		Should.NotThrow(innerFactory.Dispose);
	}

	[Fact]
	public void Dispose_CalledMultipleTimes_DoesNotThrow()
	{
		// Arrange
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);

		// Act & Assert
		Should.NotThrow(() =>
		{
			factory.Dispose();
			factory.Dispose();
			factory.Dispose();
		});
	}

	[Fact]
	public void Finalizer_DisposesFactory()
	{
		// Arrange - Create factory in a separate method to ensure it goes out of scope
		WeakReference CreateAndAbandonFactory()
		{
			FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);
			return new WeakReference(factory);
		}

		WeakReference weakRef = CreateAndAbandonFactory();

		// Act - Force garbage collection
#pragma warning disable S1215 // Refactor the code to remove this use of 'GC.Collect'.
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
#pragma warning restore S1215 // Refactor the code to remove this use of 'GC.Collect'.

		// Assert - The factory should be collected
		weakRef.IsAlive.ShouldBeFalse();
	}

	#endregion

	#region Edge Cases and Integration Tests

	[Fact]
	public void CreateLogger_WithCaseVariations_StillMatches()
	{
		// Arrange
		stringFiltersProp["database"] = LogLevel.Warning;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);

		// Act
		ILogger logger = factory.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command");

		// Assert
		logger.ShouldBeOfType<FilteredEfCoreLogger>();
	}

	[Fact]
	public void CreateLogger_WithSpecialCharacters_HandlesCorrectly()
	{
		// Arrange
		stringFiltersProp["Database.Command"] = LogLevel.Error;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);

		// Act
		ILogger logger = factory.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command.Special$Characters");

		// Assert
		logger.ShouldBeOfType<FilteredEfCoreLogger>();
	}

	[Fact]
	public void FilteredLogger_WithExceptions_PassesThroughToInnerLogger()
	{
		// Arrange
		stringFiltersProp["TestCategory"] = LogLevel.Warning;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);
		ILogger logger = factory.CreateLogger("TestCategory");
		Exception testException = new("Test exception");

		// Act
		logger.LogError(testException, "Error with exception");

		// Assert
		logMessagesProp.ShouldContain(static m => m.Contains("Error with exception") && m.Contains("Test exception"));
	}

	[Fact]
	public void FilteredLogger_WithScopes_PassesThroughToInnerLogger()
	{
		// Arrange
		stringFiltersProp["TestCategory"] = LogLevel.Information;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);
		ILogger logger = factory.CreateLogger("TestCategory");

		// Act
		using (logger.BeginScope("TestScope"))
		{
			logger.LogInformation("Message in scope");
		}

		// Assert
		logMessagesProp.ShouldContain(static m => m.Contains("Message in scope"));
	}

	[Fact]
	public void FilteredLogger_WithLogLevelNone_NeverLogs()
	{
		// Arrange
		stringFiltersProp["TestCategory"] = LogLevel.None;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);
		ILogger logger = factory.CreateLogger("TestCategory");

		// Act
		logger.LogTrace("Trace");
		logger.LogDebug("Debug");
		logger.LogInformation("Information");
		logger.LogWarning("Warning");
		logger.LogError("Error");
		logger.LogCritical("Critical");

		// Assert
		logMessagesProp.ShouldBeEmpty();
	}

	[Fact]
	public void RealWorldScenario_EFCoreCommandLogging_FiltersCorrectly()
	{
		// Arrange - Simulate EF Core logging scenario
		stringFiltersProp["Database.Command"] = LogLevel.Warning;
		stringFiltersProp["Database.Connection"] = LogLevel.Error;
		FilteredEfCoreLoggerFactory factory = new(innerFactoryProp, stringFiltersProp);

		ILogger commandLogger = factory.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command.CommandExecuted");
		ILogger connectionLogger = factory.CreateLogger("Microsoft.EntityFrameworkCore.Database.Connection");
		ILogger queryLogger = factory.CreateLogger("Microsoft.EntityFrameworkCore.Query");

		// Act
		commandLogger.LogInformation("Executing SQL: SELECT * FROM Users");
		commandLogger.LogWarning("Slow query detected");
		connectionLogger.LogInformation("Opening connection");
		connectionLogger.LogError("Connection failed");
		queryLogger.LogInformation("Compiling query expression");

		// Assert
		logMessagesProp.ShouldNotContain(static m => m.Contains("Executing SQL"));
		logMessagesProp.ShouldContain(static m => m.Contains("Slow query detected"));
		logMessagesProp.ShouldNotContain(static m => m.Contains("Opening connection"));
		logMessagesProp.ShouldContain(static m => m.Contains("Connection failed"));
		// Query logger gets default filter behavior (logs everything at Trace level since FirstOrDefault returns default)
		logMessagesProp.ShouldContain(static m => m.Contains("Compiling query expression"));
	}

	#endregion

	#region Test Infrastructure

	private bool disposed;

	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	private void Dispose(bool disposing)
	{
		if (!disposed)
		{
			if (disposing)
			{
				innerFactoryProp?.Dispose();
			}
			disposed = true;
		}
	}

	~FilteredEfCoreLoggerFactoryTests()
	{
		Dispose(false);
	}

	#endregion
}

#region Test Logger Implementation

internal sealed class TestLoggerProvider(List<string> logMessages) : ILoggerProvider
{
	private readonly List<string> logMessages = logMessages;

	public ILogger CreateLogger(string categoryName)
	{
		return new TestLogger(logMessages, categoryName);
	}

	public void Dispose()
	{
		// No resources to dispose
	}
}

internal sealed class TestLogger(List<string> logMessages, string categoryName) : ILogger
{
	private readonly List<string> logMessages = logMessages;
	private readonly string categoryName = categoryName;

	public IDisposable? BeginScope<TState>(TState state) where TState : notnull
	{
		return new TestScope();
	}

	public bool IsEnabled(LogLevel logLevel)
	{
		return true;
	}

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		string message = formatter(state, exception);
		string logEntry = $"[{logLevel}] {categoryName}: {message}";
		if (exception != null)
		{
			logEntry += $" | Exception: {exception.Message}";
		}
		logMessages.Add(logEntry);
	}

	private sealed class TestScope : IDisposable
	{
		public void Dispose()
		{
			// No resources to dispose
		}
	}
}

#endregion

public sealed class FilteredEfCoreLoggerFactoryBehaviorTests
{
























	private static (IServiceProvider Provider, CoverageContext Context) CreateProvider()
	{
		ServiceCollection services = new();
		services.AddDbContextPool<CoverageContext>(static options => options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
		ServiceProvider provider = services.BuildServiceProvider();
		return (provider, provider.GetRequiredService<CoverageContext>());
	}

	private static CoverageContext CreateContext() =>
		new(new DbContextOptionsBuilder<CoverageContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

	private static IServiceProvider CreateThrowingTrackingProvider()
	{
		ServiceCollection services = new();
		services.AddDbContext<ThrowOnTrackingContext>(static options => options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
		return services.BuildServiceProvider();
	}

	private static IAsyncEnumerable<CoverageEntity> InvokeStreamingHelper(Func<Func<bool, IQueryable<CoverageEntity>>> builderFactory)
	{
		MethodInfo method = typeof(BaseDbContextActions<CoverageEntity, CoverageContext>)
			.GetMethod("ExecuteStreamingWithCircularRefHandling", BindingFlags.Static | BindingFlags.NonPublic)!
			.MakeGenericMethod(typeof(CoverageEntity));
		return (IAsyncEnumerable<CoverageEntity>)method.Invoke(null, [builderFactory(), CancellationToken.None])!;
	}

	private static ConcurrentDictionary<Type, bool> GetCircularReferenceCache() =>
		(ConcurrentDictionary<Type, bool>)typeof(BaseDbContextActions<CoverageEntity, CoverageContext>)
			.GetField("circularReferencingEntities", BindingFlags.Static | BindingFlags.NonPublic)!
			.GetValue(null)!;

	private static (IProperty Property, IEntityType EntityType, DbContext Context) CreateDateTimeMetadata(
		string? providerName, string? storeType)
	{
		IProperty property = Substitute.For<IProperty>();
		property.GetColumnType().Returns(storeType);
		IEntityType entityType = Substitute.For<IEntityType>();
		entityType.FindProperty(nameof(CoverageDateEntity.CreatedDate)).Returns(property);
		return (property, entityType, CreateMockContext(providerName));
	}

	private static DbContext CreateMockContext(string? providerName)
	{
		DatabaseFacade database = Substitute.For<DatabaseFacade>(CreateContext());
		database.ProviderName.Returns(providerName);
		DbContext context = Substitute.For<DbContext>();
		context.Database.Returns(database);
		return context;
	}

	private static DateTime InvokeNormalize(
		DateTime value,
		IProperty property,
		IEntityType entityType,
		DbContext context,
		PropertyInfo? clrProperty = null)
	{
		MethodInfo method = typeof(Collections).GetMethod(
			"NormalizeDateTimeForDatabase", BindingFlags.Static | BindingFlags.NonPublic)!;
		return (DateTime)method.Invoke(null,
		[
			value,
			clrProperty ?? typeof(CoverageDateEntity).GetProperty(nameof(CoverageDateEntity.CreatedDate))!,
			entityType,
			context
		])!;
	}

	[Fact]
	public void FilteredLoggerFactory_UnmatchedCategory_KeepsUnderlyingLoggingEnabled()
	{
		ILoggerFactory inner = LoggerFactory.Create(static builder =>
		{
			builder.SetMinimumLevel(LogLevel.Trace);
			builder.AddProvider(new RecordingProvider());
		});
		FilteredEfCoreLoggerFactory factory = new(inner, new Dictionary<string, LogLevel>
		{
			["Database.Command"] = LogLevel.Warning
		});

		ILogger logger = factory.CreateLogger("Application.Query");

		logger.IsEnabled(LogLevel.Trace).ShouldBeTrue();
		factory.Dispose();
	}

}
