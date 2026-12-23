using NamePlaceThing.Recovery;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Numerics;
using NamePlaceThing.Review;

namespace NamePlaceThing.Scoring
{
    // Server-owned. Only a locked review result may enter this system.
    public sealed class ScoringSystem
    {
        private readonly Dictionary<string, CategoryScoreResult> _completed = new Dictionary<string, CategoryScoreResult>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _totals = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<int, Dictionary<string, int>> _roundTotals = new Dictionary<int, Dictionary<string, int>>();

        #region Awards and standings
        public CategoryScoreResult ScoreLockedCategory(LockedCategoryResult locked, IEnumerable<string> originalParticipantIdentities)
        {
            if (locked == null) throw new ArgumentNullException(nameof(locked));
            if (originalParticipantIdentities == null) throw new ArgumentNullException(nameof(originalParticipantIdentities));
            if (locked.Round <= 0 || string.IsNullOrEmpty(locked.CategoryId)) throw new ArgumentException("Invalid locked category.");
            string key = CategoryKey(locked.Round, locked.CategoryId);
            if (_completed.TryGetValue(key, out var existing)) return existing;

            var identities = new List<string>();
            var identitySet = new HashSet<string>(StringComparer.Ordinal);
            foreach (string identity in originalParticipantIdentities)
            {
                if (string.IsNullOrEmpty(identity)) throw new ArgumentException("Participant identity is empty.");
                if (!identitySet.Add(identity)) throw new ArgumentException("Duplicate participant identity.");
                identities.Add(identity);
            }
            if (identities.Count > 20) throw new ArgumentException("At most 20 original participants are supported.");
            identities.Sort(StringComparer.Ordinal);

            var choiceSets = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var canonical = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string identity in identities) choiceSets.Add(identity, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            foreach (LockedReviewAnswer answer in locked.Answers)
            {
                if (!answer.IsValid || !choiceSets.TryGetValue(answer.AuthorIdentity ?? string.Empty, out var choices)) continue;
                string normalized = answer.Text?.Trim();
                if (string.IsNullOrEmpty(normalized)) continue;
                choices.Add(normalized);
                if (!canonical.TryGetValue(normalized, out string prior) || StringComparer.Ordinal.Compare(normalized, prior) < 0)
                    canonical[normalized] = normalized;
            }
            var words = new List<string>(canonical.Values);
            words.Sort(CompareAnswers);
            var wordIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < words.Count; i++) wordIndex.Add(words[i], i);

            var solver = new FlowSolver(identities.Count, words.Count);
            BigInteger radix = words.Count + 1;
            BigInteger place = BigInteger.One;
            var places = new BigInteger[identities.Count];
            for (int i = identities.Count - 1; i >= 0; i--) { places[i] = place; place *= radix; }
            BigInteger scoreWeight = place;
            for (int i = 0; i < identities.Count; i++)
            {
                foreach (string choice in choiceSets[identities[i]])
                {
                    int j = wordIndex[choice];
                    solver.AddChoice(i, j, (j + 1) * places[i]);
                }
            }
            solver.Solve(scoreWeight);
            var selected = solver.SelectedWords();
            var counts = new int[words.Count];
            foreach (int word in selected) if (word >= 0) counts[word]++;
            var awards = new CategoryAward[identities.Count];
            for (int i = 0; i < identities.Count; i++)
            {
                int word = selected[i];
                int points = word < 0 ? 0 : counts[word] == 1 ? 10 : 5;
                awards[i] = new CategoryAward(identities[i], word < 0 ? string.Empty : words[word], points);
            }
            return new CategoryScoreResult(locked.Round, locked.CategoryId, awards);
        }

        // Points count only once the owner has published the category result.
        public bool CommitCategory(CategoryScoreResult result)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            string key = CategoryKey(result.Round, result.CategoryId);
            if (_completed.ContainsKey(key)) return false;
            _completed.Add(key, result);
            if (!_roundTotals.TryGetValue(result.Round, out var round))
            { round = new Dictionary<string, int>(StringComparer.Ordinal); _roundTotals.Add(result.Round, round); }
            foreach (CategoryAward award in result.Awards)
            {
                round.TryGetValue(award.Identity, out int oldRound);
                round[award.Identity] = oldRound + award.Points;
                _totals.TryGetValue(award.Identity, out int oldTotal);
                _totals[award.Identity] = oldTotal + award.Points;
            }
            return true;
        }

        public bool IsCategoryCommitted(int round, string categoryId) => _completed.ContainsKey(CategoryKey(round, categoryId));

        private static string CategoryKey(int round, string categoryId) =>
            round.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + categoryId;

        public ScoreRow[] GetStandings(int round)
        {
            _roundTotals.TryGetValue(round, out var current);
            var rows = new List<ScoreRow>();
            foreach (var pair in _totals)
            {
                int roundPoints = 0;
                current?.TryGetValue(pair.Key, out roundPoints);
                rows.Add(new ScoreRow(pair.Key, roundPoints, pair.Value, 0));
            }
            rows.Sort((a, b) =>
            {
                int byPoints = b.TotalPoints.CompareTo(a.TotalPoints);
                return byPoints != 0 ? byPoints : StringComparer.Ordinal.Compare(a.Identity, b.Identity);
            });
            var ranked = new ScoreRow[rows.Count];
            int rank = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                if (i == 0 || rows[i].TotalPoints != rows[i - 1].TotalPoints) rank = i + 1;
                ranked[i] = new ScoreRow(rows[i].Identity, rows[i].RoundPoints, rows[i].TotalPoints, rank);
            }
            return ranked;
        }

        private static int CompareAnswers(string a, string b)
        {
            int folded = StringComparer.OrdinalIgnoreCase.Compare(a, b);
            return folded != 0 ? folded : StringComparer.Ordinal.Compare(a, b);
        }
        #endregion

        #region Exact flow optimizer
        private sealed class FlowSolver
        {
            private sealed class Edge
            {
                public int To, Reverse, Capacity, Player, Word;
                public BigInteger Cost;
            }
            private readonly List<Edge>[] _graph;
            private readonly int _players, _words, _sink;
            public FlowSolver(int players, int words)
            {
                _players = players; _words = words; _sink = 1 + players + words;
                _graph = new List<Edge>[_sink + 1];
                for (int i = 0; i < _graph.Length; i++) _graph[i] = new List<Edge>();
                for (int i = 0; i < players; i++) Add(0, 1 + i, 1, BigInteger.Zero, -1, -1);
            }
            private void Add(int from, int to, int capacity, BigInteger cost, int player, int word)
            {
                var forward = new Edge { To = to, Reverse = _graph[to].Count, Capacity = capacity, Cost = cost, Player = player, Word = word };
                var reverse = new Edge { To = from, Reverse = _graph[from].Count, Capacity = 0, Cost = -cost, Player = -1, Word = -1 };
                _graph[from].Add(forward); _graph[to].Add(reverse);
            }
            public void AddChoice(int player, int word, BigInteger tieCost)
            { Add(1 + player, 1 + _players + word, 1, tieCost, player, word); }
            public void Solve(BigInteger scoreWeight)
            {
                for (int word = 0; word < _words; word++)
                {
                    int node = 1 + _players + word;
                    Add(node, _sink, 1, -10 * scoreWeight, -1, -1);
                    Add(node, _sink, _players, -5 * scoreWeight, -1, -1);
                }
                // Initial shortest distances follow the forward graph's layer order.
                var potential = new BigInteger[_graph.Length];
                for (int i = 1 + _players; i < _sink; i++)
                {
                    bool found = false; BigInteger minimum = BigInteger.Zero;
                    foreach (Edge edge in _graph[i])
                    {
                        if (edge.To >= 1 && edge.To <= _players && edge.Capacity == 0)
                        {
                            BigInteger value = -edge.Cost;
                            if (!found || value < minimum) { minimum = value; found = true; }
                        }
                    }
                    potential[i] = found ? minimum : BigInteger.Zero;
                }
                bool sinkFound = false;
                for (int i = 1 + _players; i < _sink; i++)
                {
                    if (_graph[i].Count <= 1) continue;
                    BigInteger value = potential[i] - 10 * scoreWeight;
                    if (!sinkFound || value < potential[_sink]) { potential[_sink] = value; sinkFound = true; }
                }
                for (int unit = 0; unit < _players; unit++)
                {
                    var distance = new BigInteger[_graph.Length];
                    var reached = new bool[_graph.Length];
                    var settled = new bool[_graph.Length];
                    var parentNode = new int[_graph.Length];
                    var parentEdge = new int[_graph.Length];
                    var heap = new MinHeap();
                    reached[0] = true; heap.Push(0, BigInteger.Zero);
                    while (heap.TryPop(out int node, out BigInteger value))
                    {
                        if (settled[node] || value != distance[node]) continue;
                        settled[node] = true;
                        if (node == _sink) break;
                        for (int e = 0; e < _graph[node].Count; e++)
                        {
                            Edge edge = _graph[node][e];
                            if (edge.Capacity == 0) continue;
                            BigInteger next = value + edge.Cost + potential[node] - potential[edge.To];
                            if (!reached[edge.To] || next < distance[edge.To])
                            {
                                reached[edge.To] = true; distance[edge.To] = next;
                                parentNode[edge.To] = node; parentEdge[edge.To] = e;
                                heap.Push(edge.To, next);
                            }
                        }
                    }
                    if (!reached[_sink]) break;
                    for (int i = 0; i < potential.Length; i++) if (reached[i]) potential[i] += distance[i];
                    for (int node = _sink; node != 0; node = parentNode[node])
                    {
                        Edge edge = _graph[parentNode[node]][parentEdge[node]];
                        edge.Capacity--;
                        _graph[node][edge.Reverse].Capacity++;
                    }
                }
            }
            public int[] SelectedWords()
            {
                var selected = new int[_players];
                for (int i = 0; i < selected.Length; i++) selected[i] = -1;
                for (int i = 0; i < _players; i++)
                    foreach (Edge edge in _graph[1 + i])
                        if (edge.Player == i && edge.Capacity == 0) selected[i] = edge.Word;
                return selected;
            }
            private sealed class MinHeap
            {
                private readonly List<(int Node, BigInteger Cost)> _items = new List<(int, BigInteger)>();
                public void Push(int node, BigInteger cost)
                {
                    int i = _items.Count; _items.Add((node, cost));
                    while (i > 0)
                    {
                        int parent = (i - 1) / 2;
                        if (_items[parent].Cost <= cost) break;
                        _items[i] = _items[parent]; i = parent;
                    }
                    _items[i] = (node, cost);
                }
                public bool TryPop(out int node, out BigInteger cost)
                {
                    if (_items.Count == 0) { node = 0; cost = BigInteger.Zero; return false; }
                    (node, cost) = _items[0];
                    var last = _items[_items.Count - 1]; _items.RemoveAt(_items.Count - 1);
                    if (_items.Count > 0)
                    {
                        int i = 0;
                        while (i * 2 + 1 < _items.Count)
                        {
                            int child = i * 2 + 1;
                            if (child + 1 < _items.Count && _items[child + 1].Cost < _items[child].Cost) child++;
                            if (last.Cost <= _items[child].Cost) break;
                            _items[i] = _items[child]; i = child;
                        }
                        _items[i] = last;
                    }
                    return true;
                }
            }
        }
        #endregion
        #region Private recovery
        public JObject ExportRecovery()
        {
            return RecoveryJson.Capture(new { Completed = _completed, Totals = _totals, RoundTotals = _roundTotals });
        }
        public static ScoringSystem ImportRecovery(JObject state)
        {
            var result = new ScoringSystem();
            RecoveryJson.Replace(result._completed, RecoveryJson.Read<Dictionary<string, CategoryScoreResult>>(state, "Completed"));
            RecoveryJson.Replace(result._totals, RecoveryJson.Read<Dictionary<string, int>>(state, "Totals"));
            RecoveryJson.Replace(result._roundTotals, RecoveryJson.Read<Dictionary<int, Dictionary<string, int>>>(state, "RoundTotals"));
            return result;
        }
        #endregion

    }
}
