using System;
using System.Collections.Generic;

namespace WindBot.Game
{
    /// <summary>
    /// Validates AI decisions at the protocol boundary so a deck executor or
    /// external decision provider cannot leave the duel engine waiting forever.
    /// </summary>
    public static class AiSelectionSafety
    {
        public static IList<ClientCard> NormalizeCards(
            IList<ClientCard> candidates,
            IList<ClientCard> requested,
            int min,
            int max,
            bool cancelable,
            out bool changed)
        {
            changed = false;
            var result = new List<ClientCard>();
            if (candidates == null)
                candidates = new List<ClientCard>();

            int cappedMax = max <= 0 ? candidates.Count : Math.Min(max, candidates.Count);
            int cappedMin = Math.Max(0, Math.Min(min, cappedMax));
            var usedIndexes = new HashSet<int>();

            if (requested != null)
            {
                foreach (ClientCard selected in requested)
                {
                    int candidateIndex = FindCandidateIndex(candidates, selected, usedIndexes);
                    if (candidateIndex < 0)
                    {
                        changed = true;
                        continue;
                    }
                    if (result.Count >= cappedMax)
                    {
                        changed = true;
                        break;
                    }
                    usedIndexes.Add(candidateIndex);
                    result.Add(candidates[candidateIndex]);
                }
            }
            else
            {
                changed = true;
            }

            if (result.Count == 0 && cancelable)
                return result;

            for (int i = 0; result.Count < cappedMin && i < candidates.Count; i++)
            {
                if (usedIndexes.Contains(i) || candidates[i] == null)
                    continue;
                usedIndexes.Add(i);
                result.Add(candidates[i]);
                changed = true;
            }

            if (requested != null && requested.Count != result.Count)
                changed = true;
            return result;
        }

        public static int NormalizeChainIndex(int selectedIndex, int candidateCount, bool forced, out bool changed)
        {
            changed = false;
            if (selectedIndex >= 0 && selectedIndex < candidateCount)
                return selectedIndex;
            if (!forced && selectedIndex == -1)
                return -1;
            changed = true;
            return forced && candidateCount > 0 ? 0 : -1;
        }

        public static int NormalizeOptionIndex(int selectedIndex, int optionCount, out bool changed)
        {
            changed = selectedIndex < 0 || selectedIndex >= optionCount;
            if (optionCount <= 0)
                return 0;
            return changed ? 0 : selectedIndex;
        }

        public static IList<ClientCard> NormalizeSum(
            IList<ClientCard> candidates,
            IList<ClientCard> requested,
            int sum,
            int min,
            int max,
            bool exact,
            out bool changed)
        {
            bool normalizedCards;
            IList<ClientCard> normalized = NormalizeCards(candidates, requested, min, max, false, out normalizedCards);
            if (IsValidSum(normalized, sum, min, max, exact))
            {
                changed = normalizedCards;
                return normalized;
            }

            IList<ClientCard> fallback;
            if (TryFindSumSelection(candidates, sum, min, max, exact, false, out fallback)
                || TryFindSumSelection(candidates, sum, min, max, exact, true, out fallback))
            {
                changed = true;
                return fallback;
            }

            changed = true;
            return normalized;
        }

        public static bool IsValidSum(IList<ClientCard> cards, int sum, int min, int max, bool exact)
        {
            if (cards == null)
                return false;
            int cappedMax = max <= 0 ? int.MaxValue : max;
            if (cards.Count < min || cards.Count > cappedMax)
                return false;

            int primary = 0;
            int alternate = 0;
            foreach (ClientCard card in cards)
            {
                if (card == null)
                    return false;
                primary += card.OpParam1;
                alternate += card.OpParam2 != 0 ? card.OpParam2 : card.OpParam1;
            }
            return exact ? primary == sum || alternate == sum : primary >= sum || alternate >= sum;
        }

        private static int FindCandidateIndex(IList<ClientCard> candidates, ClientCard selected, HashSet<int> usedIndexes)
        {
            if (selected == null)
                return -1;
            for (int i = 0; i < candidates.Count; i++)
                if (!usedIndexes.Contains(i) && ReferenceEquals(candidates[i], selected))
                    return i;
            for (int i = 0; i < candidates.Count; i++)
                if (!usedIndexes.Contains(i) && candidates[i] != null && candidates[i].Equals(selected))
                    return i;
            return -1;
        }

        private static bool TryFindSumSelection(
            IList<ClientCard> candidates,
            int target,
            int min,
            int max,
            bool exact,
            bool alternate,
            out IList<ClientCard> selected)
        {
            selected = new List<ClientCard>();
            if (candidates == null || candidates.Count == 0)
                return false;
            int cappedMax = max <= 0 ? candidates.Count : Math.Min(max, candidates.Count);
            int cappedMin = Math.Max(0, Math.Min(min, cappedMax));
            var path = new List<ClientCard>();
            var deadStates = new HashSet<string>();
            if (!FindSumDepthFirst(candidates, 0, target, cappedMin, cappedMax, exact, alternate, 0, path, deadStates))
                return false;
            selected = new List<ClientCard>(path);
            return true;
        }

        private static bool FindSumDepthFirst(
            IList<ClientCard> candidates,
            int index,
            int target,
            int min,
            int max,
            bool exact,
            bool alternate,
            int current,
            List<ClientCard> path,
            HashSet<string> deadStates)
        {
            if (path.Count >= min && (exact ? current == target : current >= target))
                return true;
            if (index >= candidates.Count || path.Count >= max || (exact && current > target))
                return false;
            if (path.Count + candidates.Count - index < min)
                return false;

            int stateSum = exact ? current : Math.Min(current, target);
            string state = index + ":" + path.Count + ":" + stateSum;
            if (deadStates.Contains(state))
                return false;

            ClientCard card = candidates[index];
            if (card != null)
            {
                int value = alternate && card.OpParam2 != 0 ? card.OpParam2 : card.OpParam1;
                path.Add(card);
                if (FindSumDepthFirst(candidates, index + 1, target, min, max, exact, alternate, current + value, path, deadStates))
                    return true;
                path.RemoveAt(path.Count - 1);
            }
            if (FindSumDepthFirst(candidates, index + 1, target, min, max, exact, alternate, current, path, deadStates))
                return true;
            deadStates.Add(state);
            return false;
        }
    }
}
