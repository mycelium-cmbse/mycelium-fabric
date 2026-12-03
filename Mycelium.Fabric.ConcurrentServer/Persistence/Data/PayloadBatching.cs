// ------------------------------------------------------------------------------------------------
//  <copyright file="PayloadBatching.cs" company="Starion Group S.A.">
//
//    Copyright 2026 Starion Group S.A.
//    SPDX-License-Identifier: Apache-2.0
//
//  </copyright>
//  ------------------------------------------------------------------------------------------------

namespace Mycelium.Fabric.ConcurrentServer.Persistence.Data
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Splits the versions of one kind into the batches that one statement reads or writes.
    /// </summary>
    /// <remarks>
    /// PostgreSQL limits a <c>jsonb</c> value to 268,435,455 bytes, and a batch travels as one <c>jsonb</c> array.
    /// </remarks>
    public static class PayloadBatching
    {
        /// <summary>
        /// The most versions one statement reads or writes.
        /// </summary>
        public const int MaxVersionCount = 1_000;

        /// <summary>
        /// The most bytes of payload JSON one statement writes, a quarter of what PostgreSQL allows a <c>jsonb</c> value.
        /// </summary>
        public const int MaxPayloadBytes = 64 * 1024 * 1024;

        /// <summary>
        /// Splits serialized payloads, in order, into ranges that each fit one JSON array of at most the given count and size.
        /// </summary>
        /// <param name="payloadSizes">The size in bytes of each serialized payload.</param>
        /// <param name="maxCount">The most payloads of one range.</param>
        /// <param name="maxBytes">The most bytes of the JSON array of one range, brackets and separators included.</param>
        /// <returns>The ranges, covering every payload once; a payload larger than <paramref name="maxBytes"/> forms a range of its own.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="payloadSizes"/> is <c>null</c>.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxCount"/> or <paramref name="maxBytes"/> is not positive.</exception>
        public static IReadOnlyList<Range> Split(IReadOnlyList<int> payloadSizes, int maxCount, int maxBytes)
        {
            ArgumentNullException.ThrowIfNull(payloadSizes);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCount);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);

            List<Range> ranges = [];
            var start = 0;
            long arrayBytes = 2;

            for (var position = 0; position < payloadSizes.Count; position++)
            {
                var separatorBytes = position > start ? 1 : 0;

                if (position > start && (position - start == maxCount || arrayBytes + separatorBytes + payloadSizes[position] > maxBytes))
                {
                    ranges.Add(new Range(start, position));
                    start = position;
                    arrayBytes = 2;
                    separatorBytes = 0;
                }

                arrayBytes += separatorBytes + payloadSizes[position];
            }

            if (payloadSizes.Count > start)
            {
                ranges.Add(new Range(start, payloadSizes.Count));
            }

            return ranges;
        }
    }
}
