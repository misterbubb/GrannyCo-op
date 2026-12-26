using GrannyCoop.Net;
using UnityEngine;

namespace GrannyCoop.World
{
    internal static class WireExtensions
    {
        public static ByteWriter Vector(this ByteWriter writer, Vector3 value) =>
            writer.Float(value.x).Float(value.y).Float(value.z);

        public static ByteWriter Rotation(this ByteWriter writer, Quaternion value) =>
            writer.Float(value.x).Float(value.y).Float(value.z).Float(value.w);

        public static Vector3 Vector(this ByteReader reader) =>
            new Vector3(reader.Float(), reader.Float(), reader.Float());

        public static Quaternion Rotation(this ByteReader reader) =>
            new Quaternion(reader.Float(), reader.Float(), reader.Float(), reader.Float());
    }
}
