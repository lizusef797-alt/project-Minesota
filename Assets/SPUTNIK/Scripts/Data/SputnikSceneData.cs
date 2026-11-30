using System;
using UnityEngine;

namespace Sputnik.Data
{
    // Data exported from Blender (SPUTNIK_S01_House.blend). Blender coords are Z-up; Unity = (x, z, y).
    [Serializable]
    public class MaterialRecord
    {
        public string name, shader, baseTex, normalTex, roughTex, roughChan, metalTex, metalChan, alphaTex, alphaChan, emissionTex, blend;
        public float[] baseColor, emission;
        public float roughness, metallic, alpha, emissionStrength, transmission;
    }

    [Serializable]
    public class MaterialList { public MaterialRecord[] materials; }

    [Serializable]
    public class ObjectRecord
    {
        public string name, type, collection, parent, motion, props, lightType;
        public bool hidden, lightShadow;
        public float[] loc, fwd, up, lightColor;
        public float openAngle, lightEnergy, lightSize, lightSizeY, lightRadius, spotSize, lens, sensor;

        public Vector3 Position => BlenderSpace.Point(loc);
        public Vector3 Forward => BlenderSpace.Point(fwd);
        public Vector3 Up => BlenderSpace.Point(up);
        public Quaternion Rotation => Quaternion.LookRotation(Forward, Up);
    }

    [Serializable]
    public class ObjectList
    {
        public ObjectRecord[] objects;
        public float[] worldColor;
        public float worldStrength;
    }

    public static class BlenderSpace
    {
        public static Vector3 Point(float[] v) => v == null || v.Length < 3 ? Vector3.zero : new Vector3(v[0], v[2], v[1]);
        public static Vector3 Point(Vector3 b) => new Vector3(b.x, b.z, b.y);
    }
}
