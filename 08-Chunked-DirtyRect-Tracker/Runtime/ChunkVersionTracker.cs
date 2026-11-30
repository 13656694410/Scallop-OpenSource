using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Unity2DGems.ChunkTracker
{
    [Flags]
    public enum ChangeChannel
    {
        Terrain = 1 << 0,
        Overlay = 1 << 1,
        Lighting = 1 << 2,
        Water = 1 << 3,
        Navigation = 1 << 4,
        All = (1 << 5) - 1
    }

    /// <summary>
    /// Multi-cursor chunk version tracker (16x16 cells per chunk).
    /// Eliminates event-queue allocations and full-map scans: each independent subsystem
    /// (Tilemap, Minimap, Pathfinding, Shader Texture) maintains a single <c>long cursor</c>
    /// and collects only chunks modified since its own last sync—even across pause or save loads.
    /// </summary>
    public sealed class ChunkVersionTracker
    {
        public const int ChunkSize = 16;
        private const int ChannelCount = 5;

        private readonly int _width;
        private readonly int _height;
        private readonly long[][] _versions = new long[ChannelCount][];
        private long _revision = 1;

        public int Columns { get; }
        public int Rows { get; }
        public int ChunkCount => Columns * Rows;
        public long CurrentRevision => _revision;

        public ChunkVersionTracker(int width, int height)
        {
            if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException();
            _width = width;
            _height = height;
            Columns = (width + ChunkSize - 1) / ChunkSize;
            Rows = (height + ChunkSize - 1) / ChunkSize;

            for (int ch = 0; ch < ChannelCount; ch++)
            {
                _versions[ch] = new long[ChunkCount];
                for (int c = 0; c < ChunkCount; c++)
                    _versions[ch][c] = _revision;
            }
        }

        /// <summary>
        /// Marks a logical cell and its halo neighborhood (default radius = 2 cells across chunk seams).
        /// </summary>
        public void MarkCell(int cellIndex, ChangeChannel channels, int haloRadius = 2)
        {
            if ((uint)cellIndex >= (uint)(_width * _height))
                throw new ArgumentOutOfRangeException(nameof(cellIndex));

            long next = ++_revision;
            int x = cellIndex % _width;
            int y = cellIndex / _width;

            int cx0 = Math.Max(0, x - haloRadius) / ChunkSize;
            int cy0 = Math.Max(0, y - haloRadius) / ChunkSize;
            int cx1 = Math.Min(_width - 1, x + haloRadius) / ChunkSize;
            int cy1 = Math.Min(_height - 1, y + haloRadius) / ChunkSize;

            for (int cy = cy0; cy <= cy1; cy++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    int chunkId = cy * Columns + cx;
                    for (int ch = 0; ch < ChannelCount; ch++)
                    {
                        if (((int)channels & (1 << ch)) != 0)
                            _versions[ch][chunkId] = next;
                    }
                }
            }
        }

        public void MarkAll(ChangeChannel channels = ChangeChannel.All)
        {
            long next = ++_revision;
            for (int ch = 0; ch < ChannelCount; ch++)
            {
                if (((int)channels & (1 << ch)) == 0) continue;
                for (int c = 0; c < ChunkCount; c++)
                    _versions[ch][c] = next;
            }
        }

        /// <summary>
        /// Appends all chunk indices dirtied after <paramref name="cursor"/> for <paramref name="channels"/>,
        /// then advances <paramref name="cursor"/> to the latest revision.
        /// </summary>
        public void CollectDirtyChunks(ref long cursor, ChangeChannel channels, List<int> outChunks)
        {
            outChunks.Clear();
            if (cursor == _revision) return;

            for (int c = 0; c < ChunkCount; c++)
            {
                for (int ch = 0; ch < ChannelCount; ch++)
                {
                    if (((int)channels & (1 << ch)) != 0 && _versions[ch][c] > cursor)
                    {
                        outChunks.Add(c);
                        break;
                    }
                }
            }

            cursor = _revision;
        }

        public void GetChunkBounds(int chunkId, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = (chunkId % Columns) * ChunkSize;
            y0 = (chunkId / Columns) * ChunkSize;
            x1 = Math.Min(_width, x0 + ChunkSize);
            y1 = Math.Min(_height, y0 + ChunkSize);
        }
    }

    /// <summary>
    /// Drop-in wrapper over a flat 1D array that intercepts element mutations
    /// and automatically marks the owning chunk in <see cref="ChunkVersionTracker"/>.
    /// </summary>
    public sealed class TrackedGridArray<T> : IReadOnlyList<T>
    {
        private readonly T[] _values;
        private readonly ChunkVersionTracker _tracker;
        private readonly ChangeChannel _channel;

        public TrackedGridArray(int length, ChunkVersionTracker tracker, ChangeChannel channel)
        {
            _values = new T[length];
            _tracker = tracker ?? throw new ArgumentNullException(nameof(tracker));
            _channel = channel;
        }

        public int Length => _values.Length;
        public int Count => _values.Length;

        public T this[int index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _values[index];
            set
            {
                if (EqualityComparer<T>.Default.Equals(_values[index], value)) return;
                _values[index] = value;
                _tracker.MarkCell(index, _channel);
            }
        }

        public void Clear()
        {
            Array.Clear(_values, 0, _values.Length);
            _tracker.MarkAll(_channel);
        }

        public void CopyFrom(T[] source)
        {
            if (source == null || source.Length != _values.Length)
                throw new ArgumentException("Grid array length mismatch.");
            Array.Copy(source, _values, _values.Length);
            _tracker.MarkAll(_channel);
        }

        public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_values).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => _values.GetEnumerator();
    }
}
