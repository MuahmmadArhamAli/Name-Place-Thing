using NamePlaceThing.Recovery;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace NamePlaceThing.History
{
    public sealed class HistorySystem
    {
        private const int CHUNK_CHARACTERS = 1200;
        private const int MAX_CHUNK_BYTES = 4096;

        private readonly List<HistoryRoundSummary> _index = new();
        private readonly List<string> _records = new();
        private readonly Dictionary<int, string> _projected = new();

        #region Published rounds
        public bool Record(HistoryRound round)
        {
            if (round.Summary.Round != _records.Count + 1) return false;
            // Serializing here retains a detached copy regardless of later changes to live result DTOs.
            _records.Add(JsonUtility.ToJson(round));
            _index.Add(round.Summary);
            return true;
        }

        public HistoryRoundSummary[] ReadIndex() { return _index.ToArray(); }

        public HistoryRound ReadRound(int round, long revision, Func<string, string> project)
        {
            var json = GetProjected(round, revision, project);
            return json == null ? null : JsonUtility.FromJson<HistoryRound>(json);
        }
        #endregion

        #region Delivery
        public bool TryReadChunk(int round, long revision, int offset, Func<string, string> project,
            out string chunk, out bool complete)
        {
            chunk = string.Empty;
            complete = false;
            var json = GetProjected(round, revision, project);
            if (json == null || offset < 0 || offset >= json.Length) return false;
            if (offset > 0 && char.IsSurrogatePair(json[offset - 1], json[offset])) return false;

            var length = Math.Min(CHUNK_CHARACTERS, json.Length - offset);
            if (offset + length < json.Length && char.IsSurrogatePair(json[offset + length - 1], json[offset + length]))
                length--;
            chunk = json.Substring(offset, length);
            complete = offset + length == json.Length;
            return FitsChunk(chunk);
        }

        public static bool FitsChunk(string chunk)
        {
            return !string.IsNullOrEmpty(chunk) && chunk.Length <= CHUNK_CHARACTERS &&
                Encoding.UTF8.GetByteCount(chunk) <= MAX_CHUNK_BYTES &&
                chunk.Length * sizeof(char) + sizeof(int) <= MAX_CHUNK_BYTES;
        }

        private string GetProjected(int round, long revision, Func<string, string> project)
        {
            if (round < 1 || round > _records.Count || _index[round - 1].PublishedRevision != revision)
                return null;
            if (_projected.TryGetValue(round, out var json)) return json;

            // Round settings are frozen before any result is published, so this projection is stable.
            var record = JsonUtility.FromJson<HistoryRound>(_records[round - 1]);
            foreach (var category in record.Categories)
            {
                category.Label = project(category.Label);
                category.Result.ProjectDisplayText(project);
            }
            foreach (var row in record.Standings)
            {
                row.DisplayName = project(row.DisplayName);
                row.AvatarFace = project(row.AvatarFace);
            }

            json = JsonUtility.ToJson(record);
            _projected.Add(round, json);
            return json;
        }
        #endregion
        #region Private recovery
        public JObject ExportRecovery() => RecoveryJson.Capture(new { Records = _records, Index = _index });
        public static HistorySystem ImportRecovery(JObject state)
        {
            var result = new HistorySystem();
            result._records.AddRange(RecoveryJson.Read<string[]>(state, "Records"));
            result._index.AddRange(RecoveryJson.Read<HistoryRoundSummary[]>(state, "Index"));
            if (result._records.Count != result._index.Count) throw new ArgumentException("Incomplete history checkpoint.");
            return result;
        }
        #endregion

    }
}
