namespace Jus.Game.Net;

/// <summary>Marks loaded data that nothing changes after it is loaded. <see cref="ObjectSnapshot"/> neither copies
/// nor walks into it. On a property it applies to the property's value.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Field | AttributeTargets.Property, Inherited = false)]
public sealed class SharedInSnapshotsAttribute : Attribute;
