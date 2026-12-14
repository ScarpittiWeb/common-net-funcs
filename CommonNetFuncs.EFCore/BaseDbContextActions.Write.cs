using CommonNetFuncs.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;
using System.Linq.Dynamic.Core;
using System.Linq.Expressions;
using System.Text.Json;
using Z.EntityFramework.Plus;
using static CommonNetFuncs.Core.ExceptionLocation;

namespace CommonNetFuncs.EFCore;

public partial class BaseDbContextActions<TEntity, TContext> : IBaseDbContextActions<TEntity, TContext> where TEntity : class where TContext : DbContext
{
	#region Write

	/// <summary>
	/// Creates a new record in the table corresponding to type <typeparamref name="TEntity"/>.
	/// </summary>
	/// <param name="model">Record of type <typeparamref name="TEntity"/> to be added to the table.</param>
	/// <param name="removeNavigationProps">Optional: If true, all navigation properties / related entities will be removed from the main entity. Default is false.</param>
	public async Task Create(TEntity model, bool removeNavigationProps = false)
	{
		if (model == null)
		{
			throw new ArgumentNullException(nameof(model), "Model cannot be null");
		}

		await using DbContext context = ServiceProvider.GetRequiredService<TContext>();
		if (removeNavigationProps)
		{
			model.RemoveNavigationProperties(context);
		}

		try
		{
			await context.Set<TEntity>().AddAsync(model).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			logger.Error(ex, "{ErrorLocation} Error\n\tModel: {Model}", ex.GetLocationOfException(), JsonSerializer.Serialize(model, defaultJsonSerializerOptions));
		}
	}

	/// <summary>
	/// Creates a record and applies the requested behavior when it conflicts with an existing primary or unique key.
	/// </summary>
	/// <param name="model">Record of type <typeparamref name="TEntity"/> to be added.</param>
	/// <param name="conflictBehavior">Behavior to apply when a matching primary or unique key already exists.</param>
	/// <param name="removeNavigationProps">Optional: If true, navigation properties and related entities are removed.</param>
	/// <returns><see langword="true"/> when the operation completes without an error, including when the conflict is ignored.</returns>
	/// <remarks>SaveChangesAsync is called internally to persist the operation.</remarks>
	/// <exception cref="ArgumentNullException"><paramref name="model"/> is <see langword="null"/>.</exception>
	public async Task<bool> Create(TEntity model, ECreateConflictBehavior conflictBehavior, bool removeNavigationProps = false)
	{
		ArgumentNullException.ThrowIfNull(model);
		return await CreateMany([model], conflictBehavior, removeNavigationProps).ConfigureAwait(false);
	}

	/// <summary>
	/// Creates new records in the table corresponding to type <typeparamref name="TEntity"/>.
	/// </summary>
	/// <param name="model">Records of type <typeparamref name="TEntity"/> to be added to the table.</param>
	/// <param name="removeNavigationProps">Optional: If true, all navigation properties / related entities will be removed from the main entity. Default is false.</param>
	public async Task CreateMany(IEnumerable<TEntity> model, bool removeNavigationProps = false)
	{
		await using DbContext context = ServiceProvider.GetRequiredService<TContext>();
		if (removeNavigationProps)
		{
			model.SetValue(x => x.RemoveNavigationProperties(context));
		}

		try
		{
			//await context.Set<TObj>().BulkInsertAsync(model); //Doesn't give updated identity values. EF Core Extensions (Paid)
			await context.Set<TEntity>().AddRangeAsync(model).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			logger.Error(ex, "{ErrorLocation} Error\n\tModel: {Model}", ex.GetLocationOfException(), JsonSerializer.Serialize(model, defaultJsonSerializerOptions));
		}
	}

	/// <summary>
	/// Creates records and applies the requested behavior when an entity conflicts with an existing primary or unique key.
	/// </summary>
	/// <param name="model">Records of type <typeparamref name="TEntity"/> to be added.</param>
	/// <param name="conflictBehavior">Behavior to apply when a matching primary or unique key already exists.</param>
	/// <param name="removeNavigationProps">Optional: If true, navigation properties and related entities are removed.</param>
	/// <returns><see langword="true"/> when the operation completes without an error, including when all conflicts are ignored.</returns>
	/// <remarks>SaveChangesAsync is called internally to persist the operation.</remarks>
	public async Task<bool> CreateMany(IEnumerable<TEntity> model, ECreateConflictBehavior conflictBehavior, bool removeNavigationProps = false)
	{
		await using DbContext context = ServiceProvider.GetRequiredService<TContext>();
		try
		{
			List<TEntity> models = [.. model];
			if (models.Count == 0)
			{
				return false;
			}

			if (removeNavigationProps)
			{
				models.SetValue(x => x.RemoveNavigationProperties(context));
			}

			DbSet<TEntity> table = context.Set<TEntity>();
			if (conflictBehavior == ECreateConflictBehavior.Fail)
			{
				await table.AddRangeAsync(models).ConfigureAwait(false);
			}
			else if (conflictBehavior is ECreateConflictBehavior.Ignore or ECreateConflictBehavior.Update)
			{
				foreach (TEntity entity in models)
				{
					List<TEntity> conflicts = await GetCreateConflictsAsync(context, table, entity).ConfigureAwait(false);
					if (conflicts.Count == 0)
					{
						await table.AddAsync(entity).ConfigureAwait(false);
						continue;
					}

					if (conflictBehavior == ECreateConflictBehavior.Ignore)
					{
						continue;
					}

					if (conflicts.Count > 1)
					{
						throw new InvalidOperationException($"Entity conflicts with {conflicts.Count} existing records. The update target is ambiguous.");
					}

					UpdateNonKeyProperties(context, conflicts[0], entity);
				}
			}
			else
			{
				throw new ArgumentOutOfRangeException(nameof(conflictBehavior), conflictBehavior, "Unknown create conflict behavior.");
			}

			await context.SaveChangesAsync().ConfigureAwait(false);
			return true;
		}
		catch (DbUpdateException duex)
		{
			logger.Error(duex, "{ErrorLocation} DBUpdate Error\n\tModels: {Models}", duex.GetLocationOfException(), JsonSerializer.Serialize(model, defaultJsonSerializerOptions));
		}
		catch (Exception ex)
		{
			logger.Error(ex, "{ErrorLocation} Error\n\tModels: {Models}", ex.GetLocationOfException(), JsonSerializer.Serialize(model, defaultJsonSerializerOptions));
		}
		return false;
	}

	private static async Task<List<TEntity>> GetCreateConflictsAsync(DbContext context, DbSet<TEntity> table, TEntity entity)
	{
		Expression<Func<TEntity, bool>>? conflictPredicate = BuildCreateConflictPredicate(context, entity);
		if (conflictPredicate == null)
		{
			return [];
		}

		List<TEntity> conflicts = context.ChangeTracker.Entries<TEntity>().Select(static x => x.Entity).Where(conflictPredicate.Compile()).ToList();

		List<TEntity> databaseConflicts = await table.IgnoreQueryFilters().Where(conflictPredicate).ToListAsync().ConfigureAwait(false);
		foreach (TEntity conflict in databaseConflicts)
		{
			if (!conflicts.Contains(conflict, ReferenceEqualityComparer.Instance))
			{
				conflicts.Add(conflict);
			}
		}
		return conflicts;
	}

	private static Expression<Func<TEntity, bool>>? BuildCreateConflictPredicate(DbContext context, TEntity entity)
	{
		IEntityType? entityType = context.Model.FindEntityType(typeof(TEntity)) ?? throw new InvalidOperationException($"Entity type {typeof(TEntity).Name} was not found in the EF Core model.");
		ParameterExpression parameter = Expression.Parameter(typeof(TEntity), "entity");
		Expression? conflict = null;
		foreach (IReadOnlyList<IProperty> keyProperties in entityType.GetKeys().Select(static x => x.Properties.Cast<IProperty>().ToList())
			.Concat(entityType.GetIndexes().Where(static x => x.IsUnique).Select(static x => x.Properties.Cast<IProperty>().ToList())))
		{
			Expression? keyMatch = null;
			foreach (IProperty property in keyProperties)
			{
				if (property.IsShadowProperty())
				{
					keyMatch = null;
					break;
				}

				object? value = property.GetGetter().GetClrValue(entity);
				if (value == null || (property.ValueGenerated == ValueGenerated.OnAdd && Equals(value, GetDefaultValue(property.ClrType))))
				{
					keyMatch = null;
					break;
				}

				Expression propertyAccess = property.PropertyInfo != null ? Expression.Property(parameter, property.PropertyInfo) : Expression.Field(parameter, property.FieldInfo
					?? throw new InvalidOperationException($"Property {property.Name} on {typeof(TEntity).Name} is not backed by a CLR member."));
				BinaryExpression equality = Expression.Equal(propertyAccess, Expression.Constant(value, property.ClrType));
				keyMatch = keyMatch == null ? equality : Expression.AndAlso(keyMatch, equality);
			}

			if (keyMatch != null)
			{
				conflict = conflict == null ? keyMatch : Expression.OrElse(conflict, keyMatch);
			}
		}

		return conflict == null ? null : Expression.Lambda<Func<TEntity, bool>>(conflict, parameter);
	}

	private static object? GetDefaultValue(Type type)
	{
		return type.IsValueType ? Activator.CreateInstance(type) : null;
	}

	private static void UpdateNonKeyProperties(DbContext context, TEntity existing, TEntity model)
	{
		IEntityType entityType = context.Model.FindEntityType(typeof(TEntity)) ?? throw new InvalidOperationException($"Entity type {typeof(TEntity).Name} was not found in the EF Core model.");
		IKey primaryKey = entityType.FindPrimaryKey() ?? throw new InvalidOperationException($"Entity type {typeof(TEntity).Name} does not have a primary key.");
		EntityEntry<TEntity> existingEntry = context.Entry(existing);

		foreach (IProperty property in entityType.GetProperties().Where(x => !primaryKey.Properties.Contains(x) && !x.IsShadowProperty() && x.ValueGenerated == ValueGenerated.Never))
		{
			existingEntry.Property(property.Name).CurrentValue = property.GetGetter().GetClrValue(model);
		}
	}

	/// <summary>
	/// Delete record in the table corresponding to type <typeparamref name="TEntity"/> matching the object of type <typeparamref name="TEntity"/> passed in.
	/// </summary>
	/// <param name="model">Record of type <typeparamref name="TEntity"/> to delete.</param>
	/// <param name="removeNavigationProps">Optional: If true, all navigation properties / related entities will be removed from the main entity. Default is false.</param>
	/// <param name="globalFilterOptions">Optional: Global filter options (not applicable to this operation as it works with loaded entities).</param>
	public void DeleteByObject(TEntity model, bool removeNavigationProps = false, GlobalFilterOptions? globalFilterOptions = null)
	{
		using DbContext context = ServiceProvider.GetRequiredService<TContext>();

		try
		{
			if (removeNavigationProps)
			{
				model.RemoveNavigationProperties(context);
			}

			// Note: Global filters don't apply to Remove operations on already-loaded entities
			DbSet<TEntity> table = context.Set<TEntity>();
			table.Remove(model);
		}
		catch (Exception ex)
		{
			logger.Error(ex, "{ErrorLocation} Error\n\tModel: {Model}", ex.GetLocationOfException(), JsonSerializer.Serialize(model, defaultJsonSerializerOptions));
		}
	}

	/// <summary>
	/// Delete record in the table corresponding to type <typeparamref name="TEntity"/> matching the primary key passed in.
	/// </summary>
	/// <param name="key">Key of the record of type <typeparamref name="TEntity"/> to delete.</param>
	/// <param name="globalFilterOptions">Optional: Options for controlling global query filters.</param>
	/// <returns><see langword="bool"/> indicating success.</returns>
	public async Task<bool> DeleteByKey(object key, GlobalFilterOptions? globalFilterOptions = null)
	{
		await using DbContext context = ServiceProvider.GetRequiredService<TContext>();
		DbSet<TEntity> table = context.Set<TEntity>();
		try
		{
			TEntity? deleteItem = null;
			if (globalFilterOptions?.DisableAllFilters == true || (globalFilterOptions?.FilterNamesToDisable.AnyFast() ?? false))
			{
				// Need to apply global filter options to the query in order to find the entity to delete, since Find/FindAsync does not allow for ignoring filters
				// Build query directly in this context to avoid cross-context issues

				// Get or create an expression builder for this entity type
				Func<object, Expression<Func<TEntity, bool>>> expressionBuilder = GetSingleKeyExpressionBuilder(context);

				// Build the expression with the actual primary key value
				Expression<Func<TEntity, bool>> lambda = expressionBuilder(key);

				IQueryable<TEntity> query = table.Where(lambda);

				// Apply filter disabling
				if (globalFilterOptions.FilterNamesToDisable.AnyFast())
				{
					query = query.IgnoreQueryFilters(globalFilterOptions.FilterNamesToDisable);
				}
				else if (globalFilterOptions.DisableAllFilters)
				{
					query = query.IgnoreQueryFilters();
				}

				deleteItem = await query.FirstOrDefaultAsync().ConfigureAwait(false);
			}
			else
			{
				deleteItem = await table.FindAsync(key).ConfigureAwait(false);
			}

			if (deleteItem != null)
			{
				table.Remove(deleteItem);
				return true;
			}
			//changes = await table.DeleteByKeyAsync(key); //EF Core +, Does not require save changes, Does not work with PostgreSQL
		}
		catch (Exception ex)
		{
			logger.Error(ex, "{ErrorLocation} Error\n\tKey: {Key}", ex.GetLocationOfException(), JsonSerializer.Serialize(key));
		}
		return false;
	}

	/// <summary>
	/// Delete records in the table corresponding to type <typeparamref name="TEntity"/> matching the enumerable objects of type <typeparamref name="TEntity"/> passed in.
	/// </summary>
	/// <param name="models">Records of type <typeparamref name="TEntity"/> to delete.</param>
	/// <param name="removeNavigationProps">Optional: If true, all navigation properties / related entities will be removed from the main entity. Default is false.</param>
	/// <param name="globalFilterOptions">Optional: Global filter options (not applicable to this operation as it works with loaded entities).</param>
	/// <returns><see langword="bool"/> indicating success.</returns>
	public bool DeleteMany(IEnumerable<TEntity> models, bool removeNavigationProps = false, GlobalFilterOptions? globalFilterOptions = null)
	{
		using DbContext context = ServiceProvider.GetRequiredService<TContext>();
		try
		{
			if (removeNavigationProps)
			{
				models.SetValue(x => x.RemoveNavigationProperties(context));
			}

			// Note: Global filters don't apply to RemoveRange operations on already-loaded entities
			DbSet<TEntity> table = context.Set<TEntity>();
			table.RemoveRange(models); //Requires separate save
			return true;
		}
		catch (Exception ex)
		{
			logger.Error(ex, "{ErrorLocation} Error\n\tModel: {Models}", ex.GetLocationOfException(), JsonSerializer.Serialize(models, defaultJsonSerializerOptions));
		}
		return false;
	}

	/// <summary>
	/// Delete records in the table corresponding to type <typeparamref name="TEntity"/> matching the where expression passed in.
	/// </summary>
	/// <param name="whereExpression">Expression to filter the records to delete.</param>
	/// <returns>The number of records deleted, or <see langword="null"/> if there was an error.</returns>
	/// <param name="cancellationToken">Optional: Cancellation token for this operation.</param>
	public async Task<int?> DeleteMany(Expression<Func<TEntity, bool>> whereExpression, GlobalFilterOptions? globalFilterOptions = null, CancellationToken cancellationToken = default)
	{
		await using DbContext context = ServiceProvider.GetRequiredService<TContext>();
		try
		{
			DbSet<TEntity> table = context.Set<TEntity>();
			IQueryable<TEntity> query = ApplyGlobalFilters(table, globalFilterOptions);
			return await query.AsNoTracking().Where(whereExpression).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			logger.Error(ex, "{ErrorLocation} Error\n\tDelete Many Error", ex.GetLocationOfException());
		}
		return null;
	}

	/// <summary>
	/// Delete records in the table corresponding to type <typeparamref name="TEntity"/> matching the enumerable objects of type <typeparamref name="TEntity"/> passed in.
	/// </summary>
	/// <param name="models">Records of type <typeparamref name="TEntity"/> to delete.</param>
	/// <param name="removeNavigationProps">Optional: If true, all navigation properties / related entities will be removed from the main entity. Default is false.</param>
	/// <param name="globalFilterOptions">Optional: Global filter options (not applicable to this operation as it works with loaded entities).</param>
	/// <returns><see langword="bool"/> indicating success.</returns>
	public async Task<bool> DeleteManyTracked(IEnumerable<TEntity> models, bool removeNavigationProps = false, GlobalFilterOptions? globalFilterOptions = null)
	{
		await using DbContext context = ServiceProvider.GetRequiredService<TContext>();
		try
		{
			if (removeNavigationProps)
			{
				models.SetValue(x => x.RemoveNavigationProperties(context));
			}

			// Note: Global filters don't apply to DeleteRangeByKeyAsync operations
			DbSet<TEntity> table = context.Set<TEntity>();
			await table.DeleteRangeByKeyAsync(models).ConfigureAwait(false); //EF Core +, Does not require separate save
			return true;
		}
		catch (Exception ex)
		{
			logger.Error(ex, "{ErrorLocation} Error\n\tModel: {Models}", ex.GetLocationOfException(), JsonSerializer.Serialize(models, defaultJsonSerializerOptions));
		}
		return false;
	}

	/// <summary>
	/// Delete records in the table corresponding to type <typeparamref name="TEntity"/> matching the enumerable objects of type <typeparamref name="TEntity"/> passed in.
	/// </summary>
	/// <param name="keys">Keys of type <typeparamref name="TEntity"/> to delete.</param>
	/// <param name="globalFilterOptions">Optional: Global filter options (not applicable to this operation).</param>
	/// <returns><see langword="bool"/> indicating success.</returns>
	public async Task<bool> DeleteManyByKeys(IEnumerable<object> keys, GlobalFilterOptions? globalFilterOptions = null) //Does not work with PostgreSQL, not testable
	{
		await using DbContext context = ServiceProvider.GetRequiredService<TContext>();
		try
		{
			// Note: Global filters don't apply to DeleteRangeByKeyAsync operations
			DbSet<TEntity> table = context.Set<TEntity>();
			await table.DeleteRangeByKeyAsync(keys).ConfigureAwait(false); //EF Core +, Does not require separate save
			return true;
		}
		catch (Exception ex)
		{
			logger.Error(ex, "{ErrorLocation} Error\n\tKeys: {Keys}", ex.GetLocationOfException(), JsonSerializer.Serialize(keys));
		}
		return false;
	}

	/// <summary>
	/// Mark an entity as modified in order to be able to persist changes to the database upon calling context.SaveChanges().
	/// </summary>
	/// <param name="model">The modified entity.</param>
	/// <param name="removeNavigationProps">Optional: If true, all navigation properties / related entities will be removed from the main entity. Default is false.</param>
	public void Update(TEntity model, bool removeNavigationProps = false) //Send in modified object
	{
		using DbContext context = ServiceProvider.GetRequiredService<TContext>();
		if (removeNavigationProps)
		{
			model.RemoveNavigationProperties(context);
		}
		context.Entry(model).State = EntityState.Modified;
	}

	/// <summary>
	/// Mark an entity as modified in order to be able to persist changes to the database upon calling context.SaveChanges().
	/// </summary>
	/// <param name="models">The modified entity.</param>>
	/// <param name="removeNavigationProps">Optional: If true, all navigation properties / related entities will be removed from the main entity. Default is false.</param>
	/// <returns><see langword="bool"/> indicating success.</returns>
	public bool UpdateMany(List<TEntity> models, bool removeNavigationProps = false, CancellationToken cancellationToken = default) //Send in modified objects
	{
		try
		{
			using DbContext context = ServiceProvider.GetRequiredService<TContext>();
			if (removeNavigationProps)
			{
				models.SetValue(x => x.RemoveNavigationProperties(context), cancellationToken: cancellationToken);
			}
			//await context.BulkUpdateAsync(models); EF Core Extensions (Paid)
			context.UpdateRange(models);
			return true;
		}
		catch (DbUpdateException duex)
		{
			logger.Error(duex, "{ErrorLocation} DBUpdate Error\n\tModels: {Models}", duex.GetLocationOfException(), JsonSerializer.Serialize(models));
		}
		catch (Exception ex)
		{
			logger.Error(ex, "{ErrorLocation} Error\n\tModels: {Models}", ex.GetLocationOfException(), JsonSerializer.Serialize(models));
		}
		return false;
	}

	/// <summary>
	/// Executes an update operation on records matching the where expression without loading them into memory.
	/// Uses EF Core's ExecuteUpdate for efficient bulk updates.
	/// </summary>
	/// <param name="whereExpression">A linq expression used to filter records to update.</param>
	/// <param name="updateSetters"><see cref="UpdateSettersBuilder"/> defining the properties to update and how to update them.</param>
	/// <param name="queryTimeout">Optional: Override the database default for query timeout. Default is <see langword="null"/>.</param>
	/// <param name="cancellationToken">Optional: Cancellation token for this operation.</param>
	/// <returns>The number of records affected by the update operation, or <see langword="null"/> if there was an error.</returns>
	public async Task<int?> UpdateMany(Expression<Func<TEntity, bool>> whereExpression, Action<UpdateSettersBuilder<TEntity>> updateSetters,
		TimeSpan? queryTimeout = null, GlobalFilterOptions? globalFilterOptions = null, CancellationToken cancellationToken = default)
	{
		try
		{
			await using DbContext context = ServiceProvider.GetRequiredService<TContext>();
			if (queryTimeout != null)
			{
				context.Database.SetCommandTimeout((TimeSpan)queryTimeout);
			}

			DbSet<TEntity> table = context.Set<TEntity>();
			IQueryable<TEntity> query = ApplyGlobalFilters(table, globalFilterOptions);
			return await query.AsNoTracking().Where(whereExpression).ExecuteUpdateAsync(updateSetters, cancellationToken).ConfigureAwait(false);
		}
		catch (DbUpdateException duex)
		{
			logger.Error(duex, "{ErrorLocation} DBUpdate Error", duex.GetLocationOfException());
		}
		catch (Exception ex)
		{
			logger.Error(ex, ErrorLocationTemplate, ex.GetLocationOfException());
		}
		return null;
	}

	/// <summary>
	/// Persist any tracked changes to the database.
	/// </summary>
	/// <returns><see langword="bool"/> indicating success.</returns>
	public async Task<bool> SaveChanges()
	{
		try
		{
			await using DbContext context = ServiceProvider.GetRequiredService<TContext>();
			return await context.SaveChangesAsync().ConfigureAwait(false) > 0;
		}
		catch (DbUpdateException duex)
		{
			logger.Error(duex, "{ErrorLocation} DBUpdate Error", duex.GetLocationOfException());
		}
		catch (Exception ex)
		{
			logger.Error(ex, ErrorLocationTemplate, ex.GetLocationOfException());

		}
		return false;
	}

	#endregion Write
}
