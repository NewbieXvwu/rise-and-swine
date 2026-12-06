namespace RiseAndSwine.ModLoader
{
	/// <summary>
	/// Categorizes why a discovered or enabled mod failed validation or was
	/// excluded during dependency resolution.
	/// </summary>
	public enum ModDisableReasonKind
	{
		None = 0,
		SymlinkNotAllowed = 1,
		ManifestReadError = 2,
		ManifestTooLarge = 3,
		JsonTooDeep = 4,
		InvalidJson = 5,
		FormatInvalid = 6,
		FormatTooNew = 7,
		InvalidId = 8,
		ReservedId = 9,
		FolderNameMismatch = 10,
		MissingRequiredField = 11,
		InvalidFieldType = 12,
		FieldTooLong = 13,
		InvalidVersion = 14,
		InvalidVersionRange = 15,
		InvalidPath = 16,
		DuplicateId = 17,
		NotEnabled = 18,
		ApiVersionMismatch = 19,
		GameVersionMismatch = 20,
		CodeModsNotSupported = 21,
		MissingBundle = 22,
		MissingAssembly = 23,
		MissingDependency = 24,
		DependencyVersionMismatch = 25,
		DependencyDisabled = 26,
		DependencyCycle = 27,
	}
}
