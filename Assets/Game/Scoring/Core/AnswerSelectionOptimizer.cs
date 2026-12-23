using System;
using System.Collections.Generic;

namespace NamePlaceThing.Scoring
{
    // Exact optimizer for spec rule 5: pick at most one answer per player so the group total is highest.
    //
    // Why this is exact:
    // 1. Giving a player with any valid answer one of their words never lowers the total
    //    (an unused word adds 10, a word held by one player goes 10 -> 5+5, a shared word adds 5).
    //    So every active player is assigned and total = 5 * activePlayers + 5 * uniqueWords.
    //    The task is to maximise the number of words chosen by exactly one player.
    // 2. Take any maximum matching M and the players reachable from unmatched players by
    //    M-alternating paths (the deficient core, Gallai-Edmonds). Core players only answer core
    //    words, every core word is matched to a core player, and every other active player is
    //    matched to a non-core word. Those players keep their matched word as a unique answer,
    //    which is optimal: no assignment can beat (non-core matched players) + (best core result).
    // 3. In a core component, choose the "shared" words F; every other word T keeps exactly one
    //    player. A choice is feasible when players with no answer in F can all be matched into T.
    //    The component scores |words| - |F| unique answers, so we need the smallest feasible F.
    //    Every word in T ends with exactly one holder: the matching starts as the core maximum
    //    matching restricted to T, which covers every T word, and each alternating-path flip keeps
    //    every T word covered (it only moves a word between players or releases a non-required player).
    //    Feasibility is upward closed (adding shared words keeps F feasible). When F is infeasible the
    //    failed alternating tree Y has |N(Y)| < |Y| and N(Y) disjoint from F (the players in Y have no
    //    answer in F), so every feasible superset of F must add a word of N(Y).
    //    A breadth-first search over F that branches only on those words therefore reaches a
    //    smallest feasible F first. A core component has fewer words than players (at most 19).
    // The general problem is NP-hard (set cover reduces to it), so the search is exponential only
    // in the core size; the core is small because the game allows at most 20 players.
    //
    // Tie order: among maximum-total outcomes that give every player with a choice a selection, the
    // result is the lexicographically smallest vector of word indices, compared player 0 first.
    // Players are fixed one at a time on the smallest word for which the solver above still reaches
    // the maximum number of unique answers.
    //
    // Compression: words chosen by exactly the same player set are interchangeable. Swapping a used
    // word for an unused lower-index word of its group changes no counts and makes the vector
    // smaller, so the smallest optimum uses only the first |set| words of each group.
    internal static class AnswerSelectionOptimizer
    {
        private const int NO_MATCH = -1;
        private const int MAX_COMPONENT_WORDS = 30;

        // choices[player] lists the word indices that player may use, in ascending order.
        // Returns the selected word index for each player, or -1 for no selection.
        public static int[] Select(IReadOnlyList<int[]> choices, int wordCount)
        {
            if (choices == null) throw new ArgumentNullException(nameof(choices));
            int[][] compressed = CompressInterchangeableWords(choices, wordCount);
            return SelectSmallestMaximum(compressed, wordCount);
        }

        #region Tie order
        // Keeps only the first |set| words of each group of words that share the same player set.
        private static int[][] CompressInterchangeableWords(IReadOnlyList<int[]> choices, int wordCount)
        {
            var wordPlayers = new List<int>[wordCount];
            for (int word = 0; word < wordCount; word++) wordPlayers[word] = new List<int>();
            for (int player = 0; player < choices.Count; player++)
            {
                foreach (int word in choices[player]) wordPlayers[word].Add(player);
            }

            var keptWords = new bool[wordCount];
            var keptPerPlayerSet = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int word = 0; word < wordCount; word++)
            {
                int setSize = wordPlayers[word].Count;
                string playerSet = string.Join(",", wordPlayers[word]);
                keptPerPlayerSet.TryGetValue(playerSet, out int kept);
                if (kept >= setSize) continue;
                keptWords[word] = true;
                keptPerPlayerSet[playerSet] = kept + 1;
            }

            var compressed = new int[choices.Count][];
            for (int player = 0; player < choices.Count; player++)
            {
                var playerWords = new List<int>();
                foreach (int word in choices[player])
                {
                    if (keptWords[word]) playerWords.Add(word);
                }
                compressed[player] = playerWords.ToArray();
            }
            return compressed;
        }

        // Fixes players in order, each on the smallest word that still allows a maximum total.
        private static int[] SelectSmallestMaximum(int[][] choices, int wordCount)
        {
            int[] best = SolveMaximum(choices, wordCount);
            int targetUniqueCount = CountUniqueWords(best, wordCount);
            var restricted = (int[][])choices.Clone();
            for (int player = 0; player < choices.Length; player++)
            {
                if (choices[player].Length == 0) continue;
                int chosenWord = best[player];
                foreach (int word in choices[player])
                {
                    if (word >= chosenWord) break;
                    restricted[player] = new[] { word };
                    int[] candidate = SolveMaximum(restricted, wordCount);
                    if (CountUniqueWords(candidate, wordCount) != targetUniqueCount) continue;
                    best = candidate;
                    chosenWord = word;
                    break;
                }
                restricted[player] = new[] { chosenWord };
            }
            return best;
        }

        private static int CountUniqueWords(int[] selected, int wordCount)
        {
            var holders = new int[wordCount];
            foreach (int word in selected)
            {
                if (word != NO_MATCH) holders[word]++;
            }
            int uniqueCount = 0;
            foreach (int count in holders)
            {
                if (count == 1) uniqueCount++;
            }
            return uniqueCount;
        }
        #endregion

        #region Maximum total
        // Returns one selection with the highest total in which every player with a choice is assigned.
        private static int[] SolveMaximum(IReadOnlyList<int[]> choices, int wordCount)
        {
            int playerCount = choices.Count;
            var playerMate = new int[playerCount];
            var wordMate = new int[wordCount];
            FindMaximumMatching(choices, playerMate, wordMate);

            var corePlayers = new bool[playerCount];
            var coreWords = new bool[wordCount];
            MarkDeficientCore(choices, playerMate, wordMate, corePlayers, coreWords);

            var selected = new int[playerCount];
            for (int player = 0; player < playerCount; player++)
            {
                bool isCore = corePlayers[player];
                selected[player] = isCore ? NO_MATCH : playerMate[player];
            }

            List<int>[] wordCorePlayers = IndexCorePlayersByWord(choices, corePlayers, wordCount);
            var componentPlayers = new List<int>();
            var componentWords = new List<int>();
            var assignedToComponent = new bool[playerCount];
            for (int player = 0; player < playerCount; player++)
            {
                if (!corePlayers[player] || assignedToComponent[player]) continue;
                CollectComponent(player, choices, wordCorePlayers, assignedToComponent, componentPlayers, componentWords);
                SolveComponent(choices, wordMate, componentPlayers, componentWords, selected);
            }
            return selected;
        }
        #endregion

        #region Maximum matching and deficient core
        private static void FindMaximumMatching(IReadOnlyList<int[]> choices, int[] playerMate, int[] wordMate)
        {
            for (int i = 0; i < playerMate.Length; i++) playerMate[i] = NO_MATCH;
            for (int i = 0; i < wordMate.Length; i++) wordMate[i] = NO_MATCH;
            var visitStamp = new int[wordMate.Length];
            for (int player = 0; player < playerMate.Length; player++)
            {
                int stamp = player + 1;
                TryAugment(player, stamp, choices, playerMate, wordMate, visitStamp);
            }
        }

        private static bool TryAugment(int player, int stamp, IReadOnlyList<int[]> choices, int[] playerMate, int[] wordMate, int[] visitStamp)
        {
            foreach (int word in choices[player])
            {
                if (visitStamp[word] == stamp) continue;
                visitStamp[word] = stamp;
                int holder = wordMate[word];
                bool canTake = holder == NO_MATCH || TryAugment(holder, stamp, choices, playerMate, wordMate, visitStamp);
                if (!canTake) continue;
                wordMate[word] = player;
                playerMate[player] = word;
                return true;
            }
            return false;
        }

        // Marks players reachable from unmatched active players by alternating paths, and their words.
        private static void MarkDeficientCore(IReadOnlyList<int[]> choices, int[] playerMate, int[] wordMate, bool[] corePlayers, bool[] coreWords)
        {
            var queue = new Queue<int>();
            for (int player = 0; player < playerMate.Length; player++)
            {
                bool isActive = choices[player].Length > 0;
                if (!isActive || playerMate[player] != NO_MATCH) continue;
                corePlayers[player] = true;
                queue.Enqueue(player);
            }
            while (queue.Count > 0)
            {
                int player = queue.Dequeue();
                foreach (int word in choices[player])
                {
                    if (coreWords[word]) continue;
                    coreWords[word] = true;
                    int holder = wordMate[word];
                    if (holder == NO_MATCH || corePlayers[holder]) continue;
                    corePlayers[holder] = true;
                    queue.Enqueue(holder);
                }
            }
        }

        private static List<int>[] IndexCorePlayersByWord(IReadOnlyList<int[]> choices, bool[] corePlayers, int wordCount)
        {
            var wordCorePlayers = new List<int>[wordCount];
            for (int player = 0; player < corePlayers.Length; player++)
            {
                if (!corePlayers[player]) continue;
                foreach (int word in choices[player])
                {
                    if (wordCorePlayers[word] == null) wordCorePlayers[word] = new List<int>();
                    wordCorePlayers[word].Add(player);
                }
            }
            return wordCorePlayers;
        }

        // Core players only answer core words, so a component is closed under shared words.
        private static void CollectComponent(int startPlayer, IReadOnlyList<int[]> choices, List<int>[] wordCorePlayers, bool[] assignedToComponent, List<int> players, List<int> words)
        {
            players.Clear();
            words.Clear();
            var seenWords = new HashSet<int>();
            var queue = new Queue<int>();
            assignedToComponent[startPlayer] = true;
            queue.Enqueue(startPlayer);
            while (queue.Count > 0)
            {
                int player = queue.Dequeue();
                players.Add(player);
                foreach (int word in choices[player])
                {
                    if (!seenWords.Add(word)) continue;
                    words.Add(word);
                    foreach (int neighbour in wordCorePlayers[word])
                    {
                        if (assignedToComponent[neighbour]) continue;
                        assignedToComponent[neighbour] = true;
                        queue.Enqueue(neighbour);
                    }
                }
            }
            players.Sort();
            words.Sort();
        }
        #endregion

        #region Core component search
        private sealed class Component
        {
            public int[] PlayerMasks;
            public int[] InitialWordMate;
            public int[] WordMate;
            public int[] PlayerMate;
            public int[] DiscoveredBy;
            public bool[] Required;
            public int[] Queue;
        }

        private static void SolveComponent(IReadOnlyList<int[]> choices, int[] globalWordMate, List<int> players, List<int> words, int[] selected)
        {
            if (words.Count > MAX_COMPONENT_WORDS) throw new InvalidOperationException("Scoring core is larger than supported.");
            Component component = BuildComponent(choices, globalWordMate, players, words);

            var visited = new HashSet<int> { 0 };
            var frontier = new List<int> { 0 };
            int sharedWords = -1;
            for (int next = 0; next < frontier.Count && sharedWords < 0; next++)
            {
                int candidate = frontier[next];
                bool feasible = TryMatchRequiredPlayers(component, candidate, out int violatorWords);
                if (feasible)
                {
                    sharedWords = candidate;
                    break;
                }
                for (int word = 0; word < words.Count; word++)
                {
                    int bit = 1 << word;
                    if ((violatorWords & bit) == 0) continue;
                    int grown = candidate | bit;
                    if (visited.Add(grown)) frontier.Add(grown);
                }
            }
            if (sharedWords < 0) throw new InvalidOperationException("Scoring search found no feasible selection.");

            WriteComponentSelection(component, sharedWords, players, words, selected);
        }

        private static Component BuildComponent(IReadOnlyList<int[]> choices, int[] globalWordMate, List<int> players, List<int> words)
        {
            var localWord = new Dictionary<int, int>();
            for (int i = 0; i < words.Count; i++) localWord.Add(words[i], i);
            var localPlayer = new Dictionary<int, int>();
            for (int i = 0; i < players.Count; i++) localPlayer.Add(players[i], i);

            var component = new Component
            {
                PlayerMasks = new int[players.Count],
                InitialWordMate = new int[words.Count],
                WordMate = new int[words.Count],
                PlayerMate = new int[players.Count],
                DiscoveredBy = new int[words.Count],
                Required = new bool[players.Count],
                Queue = new int[players.Count],
            };
            for (int i = 0; i < players.Count; i++)
            {
                int mask = 0;
                foreach (int word in choices[players[i]]) mask |= 1 << localWord[word];
                component.PlayerMasks[i] = mask;
            }
            for (int i = 0; i < words.Count; i++)
            {
                int holder = globalWordMate[words[i]];
                component.InitialWordMate[i] = localPlayer[holder];
            }
            return component;
        }

        // Starts from the core matching without the shared words, then makes sure every player with no
        // shared answer holds a word, by taking words from players who could share instead.
        private static bool TryMatchRequiredPlayers(Component component, int sharedWords, out int violatorWords)
        {
            violatorWords = 0;
            int playerCount = component.PlayerMate.Length;
            int wordCount = component.WordMate.Length;
            for (int i = 0; i < playerCount; i++)
            {
                component.PlayerMate[i] = NO_MATCH;
                component.Required[i] = (component.PlayerMasks[i] & sharedWords) == 0;
            }
            for (int word = 0; word < wordCount; word++)
            {
                bool isShared = (sharedWords & (1 << word)) != 0;
                int holder = isShared ? NO_MATCH : component.InitialWordMate[word];
                component.WordMate[word] = holder;
                if (holder != NO_MATCH) component.PlayerMate[holder] = word;
            }
            for (int player = 0; player < playerCount; player++)
            {
                if (!component.Required[player] || component.PlayerMate[player] != NO_MATCH) continue;
                bool found = TryClaimWord(component, player, sharedWords, out int reachedWords);
                if (found) continue;
                violatorWords = reachedWords;
                return false;
            }
            return true;
        }

        // Breadth-first alternating search from an unmatched required player. It succeeds on a free
        // word or on a word held by a player who is not required, who then gives the word up.
        private static bool TryClaimWord(Component component, int start, int sharedWords, out int reachedWords)
        {
            reachedWords = 0;
            int head = 0;
            int tail = 0;
            component.Queue[tail++] = start;
            while (head < tail)
            {
                int player = component.Queue[head++];
                int open = component.PlayerMasks[player] & ~sharedWords & ~reachedWords;
                for (int word = 0; open != 0; word++)
                {
                    int bit = 1 << word;
                    if ((open & bit) == 0) continue;
                    open &= ~bit;
                    reachedWords |= bit;
                    component.DiscoveredBy[word] = player;
                    int holder = component.WordMate[word];
                    if (holder == NO_MATCH || !component.Required[holder])
                    {
                        FlipPath(component, start, word, holder);
                        return true;
                    }
                    component.Queue[tail++] = holder;
                }
            }
            return false;
        }

        private static void FlipPath(Component component, int start, int endWord, int releasedPlayer)
        {
            if (releasedPlayer != NO_MATCH) component.PlayerMate[releasedPlayer] = NO_MATCH;
            int word = endWord;
            while (true)
            {
                int player = component.DiscoveredBy[word];
                int previousWord = component.PlayerMate[player];
                component.WordMate[word] = player;
                component.PlayerMate[player] = word;
                if (player == start) return;
                word = previousWord;
            }
        }

        // Matched players keep their unique word; every other player shares their first shared answer.
        private static void WriteComponentSelection(Component component, int sharedWords, List<int> players, List<int> words, int[] selected)
        {
            for (int i = 0; i < players.Count; i++)
            {
                int localWord = component.PlayerMate[i];
                if (localWord == NO_MATCH) localWord = LowestBit(component.PlayerMasks[i] & sharedWords);
                selected[players[i]] = words[localWord];
            }
        }

        private static int LowestBit(int mask)
        {
            int index = 0;
            while ((mask & (1 << index)) == 0) index++;
            return index;
        }
        #endregion
    }
}
