using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using Newtonsoft.Json;
using YGOSharp.OCGWrapper.Enums;

namespace WindBot.Game.AI
{
    public class A35ActionCandidate<T>
    {
        public Dictionary<string, object> Action { get; private set; }
        public T Result { get; private set; }

        public A35ActionCandidate(Dictionary<string, object> action, T result)
        {
            Action = action;
            Result = result;
        }
    }

    public sealed class A35DecisionProvider
    {
        private const string DefaultUrl = "http://127.0.0.1:10099/choose";

        private readonly Duel _duel;
        private readonly string _url;
        private readonly int _timeoutMs;
        private readonly int _failureBackoffMs;
        private int _failureCount;
        private int _decisionCount;
        private DateTime _disabledUntilUtc = DateTime.MinValue;

        public bool Enabled { get; private set; }

        private A35DecisionProvider(Duel duel, string url, int timeoutMs, int failureBackoffMs)
        {
            _duel = duel;
            _url = string.IsNullOrWhiteSpace(url) ? DefaultUrl : url;
            _timeoutMs = Math.Max(10, timeoutMs);
            _failureBackoffMs = Math.Max(0, failureBackoffMs);
            Enabled = true;
        }

        public static A35DecisionProvider FromConfig(Duel duel)
        {
            if (!GetBoolCompat("A35", false))
                return null;

            return new A35DecisionProvider(
                duel,
                Config.GetString("A35Url", DefaultUrl),
                GetIntCompat("A35TimeoutMs", 120),
                GetIntCompat("A35FailureBackoffMs", 3000)
            );
        }

        public bool TrySelect<T>(
            string kind,
            IList<A35ActionCandidate<T>> candidates,
            Dictionary<string, object> context,
            out T selected
        )
        {
            selected = default;
            if (!Enabled || candidates == null || candidates.Count == 0)
                return false;
            if (_disabledUntilUtc > DateTime.UtcNow)
                return false;

            var request = new A35Request
            {
                kind = kind,
                player = 0,
                observation = BuildObservation(),
                legal_actions = candidates.Select(candidate => candidate.Action).ToList(),
                context = context ?? new Dictionary<string, object>()
            };

            A35Response response;
            if (!TryPost(request, out response))
                return false;
            if (response == null || !response.ok || response.index < 0 || response.index >= candidates.Count)
            {
                _failureCount++;
                if (_failureCount <= 10 || _failureCount % 20 == 0)
                    Logger.WriteLine("[A35] invalid decision response from " + _url + ": " + (response == null ? "null" : response.reason ?? ("index=" + response.index)));
                return false;
            }

            selected = candidates[response.index].Result;
            _failureCount = 0;
            _decisionCount++;
            if (_decisionCount <= 100 || _decisionCount % 50 == 0)
                Logger.WriteLine("[A35] decision " + kind + " -> " + ActionName(candidates[response.index].Action) + " index=" + response.index + FormatTop(response.top));
            return true;
        }

        private static string FormatTop(List<A35TopItem> top)
        {
            if (top == null || top.Count == 0)
                return string.Empty;

            var parts = new List<string>();
            foreach (A35TopItem item in top.Take(5))
            {
                if (item == null)
                    continue;
                parts.Add(
                    item.index.ToString(CultureInfo.InvariantCulture)
                    + ":" + (item.name ?? "unknown")
                    + ":final=" + FormatScore(item.adjusted_score)
                    + ":model=" + FormatScore(item.raw_score)
                    + ":h=" + FormatScore(item.heuristic_score)
                    + ":rule=" + FormatScore(item.rule_adjustment)
                    + ":guard=" + FormatScore(item.progress_penalty));
            }
            return parts.Count == 0 ? string.Empty : " top=[" + string.Join("; ", parts) + "]";
        }

        private static string FormatScore(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string ActionName(Dictionary<string, object> action)
        {
            object value;
            return action != null && action.TryGetValue("name", out value) ? Convert.ToString(value) : "unknown";
        }

        public Dictionary<string, object> BuildCard(ClientCard card, int description = -1)
        {
            if (card == null)
                return null;

            var result = new Dictionary<string, object>
            {
                ["code"] = card.Id,
                ["controller"] = card.Controller,
                ["location"] = (int)card.Location,
                ["sequence"] = card.Sequence,
                ["position"] = card.Position,
                ["type"] = card.Type,
                ["attack"] = card.Attack,
                ["defense"] = card.Defense,
                ["level"] = card.Level,
                ["rank"] = card.Rank,
                ["extra"] = card.LinkCount > 0 ? card.LinkCount : card.Rank,
                ["attribute"] = card.Attribute,
                ["race"] = card.Race,
                ["known"] = card.Id != 0
            };
            if (description >= 0)
                result["description"] = description;
            return result;
        }

        private bool TryPost(A35Request request, out A35Response response)
        {
            response = null;
            try
            {
                string json = JsonConvert.SerializeObject(request);
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                var http = (HttpWebRequest)WebRequest.Create(_url);
                http.Method = "POST";
                http.ContentType = "application/json";
                http.Timeout = _timeoutMs;
                http.ReadWriteTimeout = _timeoutMs;
                http.ContentLength = bytes.Length;
                using (Stream stream = http.GetRequestStream())
                    stream.Write(bytes, 0, bytes.Length);
                using (var httpResponse = (HttpWebResponse)http.GetResponse())
                using (var reader = new StreamReader(httpResponse.GetResponseStream(), Encoding.UTF8))
                {
                    response = JsonConvert.DeserializeObject<A35Response>(reader.ReadToEnd());
                }
                return response != null;
            }
            catch (Exception ex)
            {
                _failureCount++;
                if (_failureBackoffMs > 0)
                    _disabledUntilUtc = DateTime.UtcNow.AddMilliseconds(_failureBackoffMs);
                if (_failureCount <= 10 || _failureCount % 20 == 0)
                    Logger.WriteLine("[A35] decision sidecar unavailable at " + _url + ": " + ex.Message);
                return false;
            }
        }

        private Dictionary<string, object> BuildObservation()
        {
            var counts = new Dictionary<string, object>();
            var visibleCards = new Dictionary<string, object>();
            for (int player = 0; player <= 1; player++)
            {
                ClientField field = _duel.Fields[player];
                counts[player.ToString()] = new Dictionary<string, object>
                {
                    ["hand"] = SafeCount(field.Hand),
                    ["monster"] = SafeCount(field.MonsterZone),
                    ["spell"] = SafeCount(field.SpellZone),
                    ["grave"] = SafeCount(field.Graveyard),
                    ["removed"] = SafeCount(field.Banished),
                    ["extra"] = SafeCount(field.ExtraDeck)
                };
                visibleCards[player.ToString()] = new Dictionary<string, object>
                {
                    ["hand"] = BuildCardList(field.Hand),
                    ["monster"] = BuildCardList(field.MonsterZone),
                    ["spell"] = BuildCardList(field.SpellZone),
                    ["grave"] = BuildCardList(field.Graveyard),
                    ["removed"] = BuildCardList(field.Banished),
                    ["extra"] = BuildCardList(field.ExtraDeck)
                };
            }

            return new Dictionary<string, object>
            {
                ["turn"] = _duel.Turn,
                ["phase"] = (int)_duel.Phase,
                ["current_player"] = _duel.Player,
                ["life_points"] = new List<int>
                {
                    _duel.Fields[0].LifePoints,
                    _duel.Fields[1].LifePoints
                },
                ["counts"] = counts,
                ["visible_cards"] = visibleCards
            };
        }

        private List<Dictionary<string, object>> BuildCardList(IEnumerable<ClientCard> cards)
        {
            var result = new List<Dictionary<string, object>>();
            if (cards == null)
                return result;
            foreach (ClientCard card in cards)
            {
                if (card == null)
                    continue;
                result.Add(BuildCard(card));
            }
            return result;
        }

        private static int SafeCount(IEnumerable<ClientCard> cards)
        {
            return cards == null ? 0 : cards.Count(card => card != null);
        }

        private static bool GetBoolCompat(string key, bool defaultValue)
        {
            string value = Config.GetString(key, null);
            if (string.IsNullOrWhiteSpace(value))
                return defaultValue;
            value = value.Trim();
            return value.Equals("1", StringComparison.OrdinalIgnoreCase)
                || value.Equals("true", StringComparison.OrdinalIgnoreCase)
                || value.Equals("yes", StringComparison.OrdinalIgnoreCase)
                || value.Equals("on", StringComparison.OrdinalIgnoreCase);
        }

        private static int GetIntCompat(string key, int defaultValue)
        {
            string value = Config.GetString(key, null);
            if (string.IsNullOrWhiteSpace(value))
                return defaultValue;
            int parsed;
            return int.TryParse(value, out parsed) ? parsed : defaultValue;
        }

        private class A35Request
        {
            public string kind;
            public int player;
            public Dictionary<string, object> observation;
            public List<Dictionary<string, object>> legal_actions;
            public Dictionary<string, object> context;
        }

        private class A35Response
        {
            public bool ok;
            public int index;
            public string reason;
            public List<A35TopItem> top;
        }

        private class A35TopItem
        {
            public int index;
            public string name;
            public int? action_index;
            public double raw_score;
            public double heuristic_score;
            public double rule_adjustment;
            public double progress_penalty;
            public double adjusted_score;
        }
    }
}
