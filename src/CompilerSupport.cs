namespace System.Runtime.CompilerServices
{
    /// <summary>
    /// Needed for the "unmanaged" constraint. The generated game assemblies contain an unusable copy that the
    /// compiler would otherwise pick up.
    /// </summary>
    internal sealed class IsUnmanagedAttribute : Attribute { }
}
