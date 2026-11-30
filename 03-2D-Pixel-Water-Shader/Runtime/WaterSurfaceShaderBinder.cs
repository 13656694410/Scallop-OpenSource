using UnityEngine;

namespace Unity2DGems.Water2D
{
    /// <summary>
    /// Binds global shader textures and matrices consumed by <c>PixelWaterSurfaceCommon.hlsl</c>
    /// and <c>PixelWaterReflection.shader</c> so sea, river, lake, and rain puddles share one pass
    /// with zero extra water meshes.
    /// </summary>
    public static class WaterSurfaceShaderBinder
    {
        private static readonly int IndicesId = Shader.PropertyToID("_SurfaceIndices");
        private static readonly int MasksId = Shader.PropertyToID("_SurfaceMasks");
        private static readonly int FieldId = Shader.PropertyToID("_SurfaceField");
        private static readonly int OccupancyId = Shader.PropertyToID("_SurfaceOccupancy");
        private static readonly int WorldToGridId = Shader.PropertyToID("_SurfaceWorldToGrid");
        private static readonly int SizeId = Shader.PropertyToID("_SurfaceSize");
        private static readonly int MaskSizeId = Shader.PropertyToID("_SurfaceMaskSize");
        private static readonly int WeatherId = Shader.PropertyToID("_SurfaceWeather");
        private static readonly int EnabledId = Shader.PropertyToID("_SurfaceEnabled");
        private static readonly int ReflectionLightId = Shader.PropertyToID("_ReflectionLight");

        public static void BindMaps(
            Texture2D dualGridIndices,
            Texture2D dualGridMaskAtlas,
            Texture2D depthAndKindField,
            Texture2D groundOccupancy,
            int logicalWidth,
            int logicalHeight)
        {
            Shader.SetGlobalTexture(IndicesId, dualGridIndices);
            Shader.SetGlobalTexture(MasksId, dualGridMaskAtlas);
            Shader.SetGlobalTexture(FieldId, depthAndKindField);
            Shader.SetGlobalTexture(OccupancyId, groundOccupancy);
            Shader.SetGlobalVector(SizeId, new Vector4(logicalWidth, logicalHeight, logicalWidth + 1, logicalHeight + 1));

            if (dualGridMaskAtlas != null)
                Shader.SetGlobalVector(MaskSizeId, new Vector4(dualGridMaskAtlas.width, dualGridMaskAtlas.height, 0f, 0f));

            Shader.SetGlobalFloat(EnabledId, 1f);
        }

        public static void SetWorldGridBasis(Vector3 origin, Vector3 cellStepX, Vector3 cellStepY)
        {
            var basis = Matrix4x4.identity;
            basis.SetColumn(0, new Vector4(cellStepX.x, cellStepX.y, cellStepX.z, 0f));
            basis.SetColumn(1, new Vector4(cellStepY.x, cellStepY.y, cellStepY.z, 0f));
            Vector3 z = Vector3.Cross(cellStepX, cellStepY).normalized;
            basis.SetColumn(2, new Vector4(z.x, z.y, z.z, 0f));
            basis.SetColumn(3, new Vector4(origin.x, origin.y, origin.z, 1f));
            Shader.SetGlobalMatrix(WorldToGridId, basis.inverse);
        }

        public static void UpdateWeatherAndTime(float wetness01, float timeSeconds, int puddleSeed, Color reflectionTint, float nightLampWeight = 0f)
        {
            Shader.SetGlobalVector(WeatherId, new Vector4(Mathf.Clamp01(wetness01), timeSeconds, puddleSeed, 0f));
            Shader.SetGlobalVector(ReflectionLightId, new Vector4(reflectionTint.r, reflectionTint.g, reflectionTint.b, Mathf.Clamp01(nightLampWeight)));
        }

        public static void Disable()
        {
            Shader.SetGlobalFloat(EnabledId, 0f);
        }
    }
}
