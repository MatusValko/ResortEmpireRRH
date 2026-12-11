using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

using Unity.Profiling;
using UnityEngine;

namespace ResortEmpire.Waves
{
    internal sealed class ProgressFile
    {
        [Serializable]
        private sealed class Entry
        {
            public long Generation;
            public string Payload;
            public string Checksum;
        }


        private static readonly ProfilerMarker SerializeMarker = new("ProgressSave.Serialize");

        private static readonly ProfilerMarker WriteMarker = new("ProgressSave.Write");

        private readonly string _directory;

        private int _currentSlot = -1;

        private long _generation;


        internal int CurrentSlot => _currentSlot;


        internal ProgressFile(string directory)
        {
            _directory = directory;
        }


        internal T Load<T>(Func<T, bool> isValid, int excludedSlots = 0) where T : class
        {
            Entry[] entries = new Entry[2];
            for (int slot = 0; slot < 2; slot++)
            {
                string path = GetPath(slot);
                if (!File.Exists(path))
                    continue;

                try
                {
                    Entry entry = JsonUtility.FromJson<Entry>(File.ReadAllText(path));
                    if (entry == null || entry.Generation is <= 0 or long.MaxValue || string.IsNullOrEmpty(entry.Payload)
                        || entry.Checksum != Checksum(entry.Generation, entry.Payload))
                        throw new InvalidDataException("Invalid save checksum.");

                    entries[slot] = entry;
                }
                catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                {
                    Debug.LogWarning($"Could not read progress slot {slot}: {exception.Message}");
                }
            }

            long firstGeneration = entries[0]?.Generation ?? 0;
            long secondGeneration = entries[1]?.Generation ?? 0;
            _generation = Math.Max(firstGeneration, secondGeneration);
            int newest = secondGeneration > firstGeneration ? 1 : 0;
            for (int index = 0; index < 2; index++)
            {
                int slot = index == 0 ? newest : 1 - newest;
                Entry entry = entries[slot];
                if (entry == null || (excludedSlots & (1 << slot)) != 0)
                    continue;

                try
                {
                    T candidate = JsonUtility.FromJson<T>(entry.Payload);
                    if (candidate == null || !isValid(candidate))
                        throw new InvalidDataException("Unsupported or incomplete save.");

                    _currentSlot = slot;
                    return candidate;
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"Could not validate progress slot {slot}: {exception.Message}");
                }
            }

            return null;
        }


        internal bool TryWrite<T>(T snapshot) where T : class
        {
            try
            {
                int slot = _currentSlot == 0 ? 1 : 0;
                string target = GetPath(slot);
                string temporary = target + ".tmp";

                long generation = _generation + 1;
                byte[] bytes;
                using (SerializeMarker.Auto())
                {
                    string payload = JsonUtility.ToJson(snapshot);
                    Entry entry = new() { Generation = generation, Payload = payload, Checksum = Checksum(generation, payload) };
                    bytes = Encoding.UTF8.GetBytes(JsonUtility.ToJson(entry));
                }

                using (WriteMarker.Auto())
                {
                    Directory.CreateDirectory(_directory);
                    using (FileStream stream = new(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush(flushToDisk: true);
                    }

                    // The last committed slot stays readable throughout the write.
                    File.Delete(target);
                    File.Move(temporary, target);
                }
                _currentSlot = slot;
                _generation = generation;

                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Debug.LogError($"Could not save progress: {exception.Message}");
                return false;
            }
        }


        private string GetPath(int slot) => Path.Combine(_directory, $"progress-{slot}.json");


        private static string Checksum(long generation, string payload)
        {
            using SHA256 sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(
                generation.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + payload)));
        }
    }
}
