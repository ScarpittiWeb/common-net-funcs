namespace CommonNetFuncs.EFCore;

/// <summary>
/// Defines how the EF Core action helpers handle records that conflict with an existing primary or unique key.
/// </summary>
public enum ECreateConflictBehavior
{
	/// <summary>
	/// Attempt the insert and fail the operation when a conflict occurs.
	/// </summary>
	Fail,

	/// <summary>
	/// Skip records that conflict with an existing primary or unique key.
	/// </summary>
	Ignore,

	/// <summary>
	/// Update the non-key properties of the existing record when a conflict occurs.
	/// </summary>
	Update
}
