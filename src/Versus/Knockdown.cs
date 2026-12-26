using GrannyCoop.Net;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Versus
{
    /// <summary>
    /// A survivor was hit by the player Granny. Her machine decides it, and every machine shows it.
    /// </summary>
    internal struct Knockdown
    {
        private const float BodyLength = 3.72f;

        public byte Victim;
        public bool UnderBed;
        public Vector3 Feet;     // Where they stood, or the floor below the bed they hide under.
        public Vector3 Eyes;     // Under a bed only.
        public Vector3 From;     // Granny's position.
        public float Distance;

        public void Write(ByteWriter writer) =>
            writer.Byte(Victim).Bool(UnderBed).Vector(Feet).Vector(Eyes).Vector(From).Float(Distance);

        public static Knockdown Read(ByteReader reader) => new Knockdown
        {
            Victim = reader.Byte(), UnderBed = reader.Bool(), Feet = reader.Vector(), Eyes = reader.Vector(),
                From = reader.Vector(), Distance = reader.Float(),
        };

        /// <summary>The horizontal direction from the survivor to Granny.</summary>
        public Vector3 ToGranny
        {
            get
            {
                Vector3 way = From - (UnderBed ? Eyes : Feet);
                way.y = 0;
                return way.magnitude < 0.05f ? Vector3.forward : way.normalized;
            }
        }

        /// <summary>Face down under the bed, with the head raised towards her.</summary>
        public void LieUnderBed(out Vector3 feet, out Quaternion rotation)
        {
            feet = new Vector3(Eyes.x, Feet.y + 0.15f, Eyes.z) - ToGranny * BodyLength;
            rotation = Quaternion.AngleAxis(83, Vector3.Cross(Vector3.up, ToGranny))
                * Quaternion.LookRotation(ToGranny);
        }
    }
}
