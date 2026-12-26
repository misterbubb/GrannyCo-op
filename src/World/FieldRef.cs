using System;
using System.Reflection;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;

namespace GrannyCoop.World
{
    /// <summary>Direct access to a field of a game script, cheap enough to poll every frame.</summary>
    public readonly unsafe struct FieldRef<T> where T : unmanaged
    {
        private readonly int offset;

        public FieldRef(Type owner, string name)
        {
            FieldInfo pointer = owner.GetField("NativeFieldInfoPtr_" + name,
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (pointer == null) throw new MissingFieldException(owner.Name, name);
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(owner.TypeHandle);
            offset = (int)IL2CPP.il2cpp_field_get_offset((IntPtr)pointer.GetValue(null));
        }

        public T Get(Il2CppObjectBase target) => *(T*)(target.Pointer + offset);
        public void Set(Il2CppObjectBase target, T value) => *(T*)(target.Pointer + offset) = value;
    }
}
