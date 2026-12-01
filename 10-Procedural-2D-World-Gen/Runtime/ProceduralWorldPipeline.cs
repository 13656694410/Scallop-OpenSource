using System;
using System.Diagnostics;

namespace Unity2DGems.ProceduralWorldGen
{
    /// <summary>
    /// Diagnostic summary returned alongside a freshly generated world.
    /// </summary>
    public sealed class WorldGenerationReport
    {
        public ProceduralWorldMap Map { get; }
        public MapValidationResult Validation { get; }
        public string Fingerprint { get; }
        public double ElapsedMilliseconds { get; }

        internal WorldGenerationReport(
            ProceduralWorldMap map,
            MapValidationResult validation,
            string fingerprint,
            double elapsedMs)
        {
            Map = map;
            Validation = validation;
            Fingerprint = fingerprint;
            ElapsedMilliseconds = elapsedMs;
        }
    }

    /// <summary>
    /// Unified single-call entry point for the 5-step deterministic 2D procedural world pipeline.
    /// Completely thread-safe and engine-agnostic: can run on background worker threads, dedicated servers, or Unity runtime.
    /// </summary>
    public static class ProceduralWorldPipeline
    {
        public static ProceduralWorldMap Generate(WorldGenSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            switch (settings.Region)
            {
                case WorldRegionPreset.FrontierIsland:
                    return FrontierIslandGenerator.Generate(settings);
                case WorldRegionPreset.EasternCoast:
                    return EasternCoastGenerator.Generate(settings);
                case WorldRegionPreset.MirrorLake:
                    return MirrorLakeGenerator.Generate(settings);
                default:
                    throw new ArgumentOutOfRangeException(nameof(settings), "Unsupported WorldRegionPreset.");
            }
        }

        public static WorldGenerationReport GenerateWithReport(WorldGenSettings settings)
        {
            var sw = Stopwatch.StartNew();
            ProceduralWorldMap map = Generate(settings);
            MapValidationResult validation = WorldMapValidator.Validate(map);
            string fingerprint = map.ComputeFingerprint();
            sw.Stop();
            return new WorldGenerationReport(map, validation, fingerprint, sw.Elapsed.TotalMilliseconds);
        }
    }
}
