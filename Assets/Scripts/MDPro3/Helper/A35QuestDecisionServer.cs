using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace MDPro3
{
    public static class A35QuestDecisionServer
    {
        private const int DefaultPort = 10099;
        private const string DefaultModelPath = "A35/a35_model.json";

        private static readonly object Sync = new object();
        private static TcpListener listener;
        private static Thread serverThread;
        private static volatile bool running;
        private static A35QuestScorer scorer;
        private static int requestCount;
        private static int activePort = DefaultPort;
        private static string lastModelPath = DefaultModelPath;
        private static string lastResolvedModelPath = string.Empty;
        private static string lastModelLoadError = string.Empty;

        public static bool IsRunning => running;
        public static int ActivePort => activePort;
        public static string ActiveUrl => "http://127.0.0.1:" + activePort + "/choose";

        public static void StartIfNeeded()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            Start();
#endif
        }

        public static string EnsureStarted()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            bool restart = false;
            lock (Sync)
            {
                if (running && IsLoopbackPortOpen(activePort))
                    return ActiveUrl;

                if (running)
                {
                    restart = true;
                    running = false;
                    try { listener?.Stop(); } catch { }
                    listener = null;
                    serverThread = null;
                }
            }

            if (restart)
                Debug.LogWarning("[A35Quest] decision server was marked running but not reachable; restarting.");
            Start();
#endif
            return GetPreferredUrl();
        }

        public static void Start()
        {
            lock (Sync)
            {
                if (running)
                    return;

                int preferredPort = ReadIntConfig("A35QuestPort", DefaultPort);
                string modelPath = Config.Get("A35QuestModel", DefaultModelPath);
                LoadScorer(modelPath, "start");

                try
                {
                    listener = StartListener(preferredPort, out activePort);
                    Config.Set("A35QuestPort", activePort.ToString());
                    Config.Set("A35QuestUrl", ActiveUrl);
                    Config.Save();
                    running = true;
                    serverThread = new Thread(ServerLoop)
                    {
                        IsBackground = true,
                        Name = "A35QuestDecisionServer"
                    };
                    serverThread.Start();
                    Debug.LogFormat(
                        "[A35Quest] decision server listening on http://127.0.0.1:{0}/choose, model={1}, loaded={2}",
                        activePort,
                        lastResolvedModelPath,
                        scorer != null && scorer.Loaded);
                }
                catch (Exception ex)
                {
                    running = false;
                    try { listener?.Stop(); } catch { }
                    listener = null;
                    Debug.LogWarning("[A35Quest] decision server failed to start: " + ex.Message);
                }
            }
        }

        public static void Stop()
        {
            lock (Sync)
            {
                running = false;
                try { listener?.Stop(); } catch { }
                listener = null;
                serverThread = null;
            }
        }

        public static string GetPreferredUrl()
        {
            if (running)
                return ActiveUrl;

            string configured = Config.Get("A35QuestUrl", null);
            if (!string.IsNullOrWhiteSpace(configured))
                return configured;

            int port = running ? activePort : ReadIntConfig("A35QuestPort", DefaultPort);
            return "http://127.0.0.1:" + port + "/choose";
        }

        private static bool IsLoopbackPortOpen(int port)
        {
            if (port <= 0 || port > 65535)
                return false;

            try
            {
                using (var client = new TcpClient())
                {
                    IAsyncResult connect = client.BeginConnect(IPAddress.Loopback, port, null, null);
                    if (!connect.AsyncWaitHandle.WaitOne(100))
                        return false;
                    client.EndConnect(connect);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static TcpListener StartListener(int preferredPort, out int selectedPort)
        {
            int start = preferredPort > 0 ? preferredPort : DefaultPort;
            for (int offset = 0; offset < 64; offset++)
            {
                int port = start + offset;
                try
                {
                    var candidate = new TcpListener(IPAddress.Loopback, port);
                    candidate.Start();
                    selectedPort = port;
                    if (port != preferredPort)
                        Debug.LogWarningFormat("[A35Quest] preferred port {0} unavailable, using {1}.", preferredPort, port);
                    return candidate;
                }
                catch (SocketException)
                {
                }
            }

            selectedPort = 0;
            throw new SocketException((int)SocketError.AddressAlreadyInUse);
        }

        private static void ServerLoop()
        {
            while (running)
            {
                try
                {
                    TcpClient client = listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(_ => HandleClient(client));
                }
                catch (SocketException)
                {
                    if (running)
                        Debug.LogWarning("[A35Quest] socket accept failed.");
                }
                catch (Exception ex)
                {
                    if (running)
                        Debug.LogWarning("[A35Quest] accept failed: " + ex.Message);
                }
            }
        }

        private static void HandleClient(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 3000;
                    client.SendTimeout = 3000;
                    using (NetworkStream stream = client.GetStream())
                    {
                        HttpRequest request = ReadRequest(stream);
                        JObject response;
                        if (request.Method == "GET" && request.Path == "/health")
                        {
                            TryEnsureScorerLoaded();
                            response = new JObject
                            {
                                ["ok"] = true,
                                ["loaded"] = scorer != null && scorer.Loaded,
                                ["requests"] = requestCount,
                                ["model"] = lastModelPath,
                                ["resolved_model"] = lastResolvedModelPath,
                                ["model_error"] = lastModelLoadError,
                                ["cwd"] = Directory.GetCurrentDirectory(),
                                ["persistent_data_path"] = Application.persistentDataPath
                            };
                        }
                        else if (request.Method == "POST" && request.Path == "/choose")
                        {
                            requestCount++;
                            response = Choose(request.Body);
                        }
                        else
                        {
                            response = Failure("not found");
                        }

                        WriteJson(stream, response);
                    }
                }
                catch (Exception ex)
                {
                    try
                    {
                        using (NetworkStream stream = client.GetStream())
                            WriteJson(stream, Failure(ex.Message));
                    }
                    catch { }
                }
            }
        }

        private static JObject Choose(string body)
        {
            TryEnsureScorerLoaded();
            if (scorer == null || !scorer.Loaded)
                return Failure("a35 quest model is not loaded");

            try
            {
                JObject payload = JObject.Parse(body);
                return scorer.Choose(payload);
            }
            catch (Exception ex)
            {
                return Failure(ex.Message);
            }
        }

        private static JObject Failure(string reason)
        {
            return new JObject
            {
                ["ok"] = false,
                ["index"] = -1,
                ["reason"] = reason ?? "failed"
            };
        }

        private static void TryEnsureScorerLoaded()
        {
            if (scorer != null && scorer.Loaded)
                return;

            string modelPath = Config.Get("A35QuestModel", DefaultModelPath);
            LoadScorer(modelPath, "lazy");
        }

        private static void LoadScorer(string modelPath, string reason)
        {
            lastModelPath = string.IsNullOrWhiteSpace(modelPath) ? DefaultModelPath : modelPath;
            lastResolvedModelPath = A35QuestScorer.ResolveModelPathForRuntime(lastModelPath);
            lastModelLoadError = string.Empty;
            scorer = A35QuestScorer.TryLoad(lastModelPath, out lastResolvedModelPath, out lastModelLoadError);
            if (scorer == null || !scorer.Loaded)
            {
                Debug.LogWarningFormat(
                    "[A35Quest] model load unavailable during {0}: model={1}, resolved={2}, error={3}, cwd={4}, persistent={5}",
                    reason,
                    lastModelPath,
                    lastResolvedModelPath,
                    lastModelLoadError,
                    Directory.GetCurrentDirectory(),
                    Application.persistentDataPath);
            }
        }

        private static HttpRequest ReadRequest(NetworkStream stream)
        {
            var headerBytes = new List<byte>(4096);
            var buffer = new byte[1];
            while (true)
            {
                int read = stream.Read(buffer, 0, 1);
                if (read <= 0)
                    throw new IOException("client closed before headers");
                headerBytes.Add(buffer[0]);
                int count = headerBytes.Count;
                if (count >= 4
                    && headerBytes[count - 4] == '\r'
                    && headerBytes[count - 3] == '\n'
                    && headerBytes[count - 2] == '\r'
                    && headerBytes[count - 1] == '\n')
                    break;
                if (count > 64 * 1024)
                    throw new IOException("request headers too large");
            }

            string headerText = Encoding.ASCII.GetString(headerBytes.ToArray());
            string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] first = lines[0].Split(' ');
            if (first.Length < 2)
                throw new IOException("bad request line");

            int contentLength = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                int sep = lines[i].IndexOf(':');
                if (sep <= 0)
                    continue;
                string key = lines[i].Substring(0, sep).Trim();
                string value = lines[i].Substring(sep + 1).Trim();
                if (key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                    int.TryParse(value, out contentLength);
            }

            string body = string.Empty;
            if (contentLength > 0)
            {
                if (contentLength > 2_000_000)
                    throw new IOException("request body too large");
                byte[] bodyBytes = new byte[contentLength];
                int offset = 0;
                while (offset < contentLength)
                {
                    int read = stream.Read(bodyBytes, offset, contentLength - offset);
                    if (read <= 0)
                        throw new IOException("client closed before body");
                    offset += read;
                }
                body = Encoding.UTF8.GetString(bodyBytes);
            }

            string path = first[1];
            int query = path.IndexOf('?');
            if (query >= 0)
                path = path.Substring(0, query);
            return new HttpRequest
            {
                Method = first[0].ToUpperInvariant(),
                Path = path,
                Body = body
            };
        }

        private static void WriteJson(NetworkStream stream, JObject payload)
        {
            byte[] body = Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));
            string header =
                "HTTP/1.1 200 OK\r\n" +
                "Content-Type: application/json; charset=utf-8\r\n" +
                "Content-Length: " + body.Length + "\r\n" +
                "Connection: close\r\n\r\n";
            byte[] headerBytes = Encoding.ASCII.GetBytes(header);
            stream.Write(headerBytes, 0, headerBytes.Length);
            stream.Write(body, 0, body.Length);
        }

        private static int ReadIntConfig(string key, int defaultValue)
        {
            string value = Config.Get(key, null);
            int parsed;
            return int.TryParse(value, out parsed) ? parsed : defaultValue;
        }

        private static double ReadDoubleConfig(string key, double defaultValue)
        {
            string value = Config.Get(key, null);
            double parsed;
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) ? parsed : defaultValue;
        }

        private static bool ReadBoolConfig(string key, bool defaultValue)
        {
            string value = Config.Get(key, null);
            if (string.IsNullOrWhiteSpace(value))
                return defaultValue;
            value = value.Trim();
            return value.Equals("1", StringComparison.OrdinalIgnoreCase)
                || value.Equals("true", StringComparison.OrdinalIgnoreCase)
                || value.Equals("yes", StringComparison.OrdinalIgnoreCase)
                || value.Equals("on", StringComparison.OrdinalIgnoreCase);
        }

        private class HttpRequest
        {
            public string Method;
            public string Path;
            public string Body;
        }

        private sealed class A35QuestScorer
        {
            private const int TypeMonster = 0x1;
            private const int TypeSpell = 0x2;
            private const int TypeTrap = 0x4;
            private const int TypeNormal = 0x10;
            private const int TypeEffect = 0x20;
            private const int TypeRitual = 0x80;
            private const int TypeFusion = 0x40;
            private const int TypeTuner = 0x1000;
            private const int TypeSynchro = 0x2000;
            private const int TypeQuickplay = 0x10000;
            private const int TypeContinuous = 0x20000;
            private const int TypeEquip = 0x40000;
            private const int TypeField = 0x80000;
            private const int TypeCounter = 0x100000;
            private const int TypeXyz = 0x800000;
            private const int TypePendulum = 0x1000000;
            private const int TypeLink = 0x4000000;

            private const int LocationDeck = 0x01;
            private const int LocationHand = 0x02;
            private const int LocationMonster = 0x04;
            private const int LocationSpell = 0x08;
            private const int LocationGrave = 0x10;
            private const int LocationRemoved = 0x20;
            private const int LocationExtra = 0x40;

            private const int PosFaceupAttack = 0x1;
            private const int PosFacedownAttack = 0x2;
            private const int PosFaceupDefense = 0x4;
            private const int PosFacedownDefense = 0x8;

            private const int HintRelease = 500;
            private const int HintDiscard = 501;
            private const int HintDestroy = 502;
            private const int HintRemove = 503;
            private const int HintToGrave = 504;
            private const int HintReturnToHand = 505;
            private const int HintAddToHand = 506;
            private const int HintToDeck = 507;
            private const int HintSpSummon = 509;
            private const int HintSet = 510;
            private const int HintFusionMaterial = 511;
            private const int HintSynchroMaterial = 512;
            private const int HintXyzMaterial = 513;
            private const int HintFaceup = 514;
            private const int HintEquip = 518;
            private const int HintRemoveXyz = 519;
            private const int HintControl = 520;
            private const int HintToField = 527;
            private const int HintLinkMaterial = 533;
            private const int HintAttackTarget = 549;
            private const int HintDisable = 573;

            private static readonly string[] Zones = { "deck", "hand", "monster", "spell", "grave", "removed", "extra" };
            private readonly Dictionary<string, double> weights;
            private readonly double modelWeight;
            private readonly double heuristicWeight;
            private readonly double ruleWeight;
            private readonly bool progressGuard;
            private readonly double repeatStatePenalty;
            private readonly double repeatStatePenaltyCap;
            private readonly double nonProgressRepeatPenalty;
            private readonly double nonProgressRepeatPenaltyCap;
            private readonly double crowdedSetSpellPenalty;
            private readonly object progressSync = new object();
            private readonly Dictionary<string, int> progressGuardCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            private readonly Dictionary<string, int> actionRepeatCounts = new Dictionary<string, int>(StringComparer.Ordinal);

            public bool Loaded => weights != null && weights.Count > 0;

            private A35QuestScorer(
                Dictionary<string, double> weights,
                double modelWeight,
                double heuristicWeight,
                double ruleWeight,
                bool progressGuard,
                double repeatStatePenalty,
                double repeatStatePenaltyCap,
                double nonProgressRepeatPenalty,
                double nonProgressRepeatPenaltyCap,
                double crowdedSetSpellPenalty)
            {
                this.weights = weights;
                this.modelWeight = modelWeight;
                this.heuristicWeight = heuristicWeight;
                this.ruleWeight = ruleWeight;
                this.progressGuard = progressGuard;
                this.repeatStatePenalty = repeatStatePenalty;
                this.repeatStatePenaltyCap = repeatStatePenaltyCap;
                this.nonProgressRepeatPenalty = nonProgressRepeatPenalty;
                this.nonProgressRepeatPenaltyCap = nonProgressRepeatPenaltyCap;
                this.crowdedSetSpellPenalty = crowdedSetSpellPenalty;
            }

            public static A35QuestScorer TryLoad(string path, out string resolved, out string error)
            {
                resolved = string.Empty;
                error = string.Empty;
                try
                {
                    resolved = ResolveModelPathForRuntime(path);
                    if (!File.Exists(resolved))
                    {
                        error = "model file not found";
                        Debug.LogWarning("[A35Quest] model file not found: " + resolved);
                        return null;
                    }

                    JObject root = JObject.Parse(File.ReadAllText(resolved, Encoding.UTF8));
                    JObject source = root["weights"] as JObject;
                    if (source == null)
                    {
                        error = "model file has no weights";
                        Debug.LogWarning("[A35Quest] model file has no weights: " + resolved);
                        return null;
                    }

                    var loaded = new Dictionary<string, double>(StringComparer.Ordinal);
                    foreach (JProperty item in source.Properties())
                        loaded[item.Name] = Num(item.Value);
                    double modelWeight = ReadDoubleConfig("A35QuestModelWeight", 1.0);
                    double heuristicWeight = ReadDoubleConfig("A35QuestHeuristicWeight", 0.001);
                    double ruleWeight = ReadDoubleConfig("A35QuestRuleWeight", 0.25);
                    bool progressGuard = ReadBoolConfig("A35QuestProgressGuard", true);
                    double repeatStatePenalty = ReadDoubleConfig("A35QuestRepeatStatePenalty", 0.85);
                    double repeatStatePenaltyCap = ReadDoubleConfig("A35QuestRepeatStatePenaltyCap", 8.0);
                    double nonProgressRepeatPenalty = ReadDoubleConfig("A35QuestNonProgressRepeatPenalty", 0.45);
                    double nonProgressRepeatPenaltyCap = ReadDoubleConfig("A35QuestNonProgressRepeatPenaltyCap", 4.0);
                    double crowdedSetSpellPenalty = ReadDoubleConfig("A35QuestCrowdedSetSpellPenalty", 6.0);

                    Debug.LogFormat(
                        "[A35Quest] loaded {0} action-advantage weights from {1}; model={2}, heuristic={3}, rule={4}, progressGuard={5}",
                        loaded.Count,
                        resolved,
                        modelWeight,
                        heuristicWeight,
                        ruleWeight,
                        progressGuard);
                    return new A35QuestScorer(
                        loaded,
                        modelWeight,
                        heuristicWeight,
                        ruleWeight,
                        progressGuard,
                        repeatStatePenalty,
                        repeatStatePenaltyCap,
                        nonProgressRepeatPenalty,
                        nonProgressRepeatPenaltyCap,
                        crowdedSetSpellPenalty);
                }
                catch (Exception ex)
                {
                    error = ex.GetType().Name + ": " + ex.Message;
                    Debug.LogWarning("[A35Quest] model load failed: " + ex.Message);
                    return null;
                }
            }

            public JObject Choose(JObject payload)
            {
                string kind = Str(payload["kind"]);
                int player = (int)Num(payload["player"]);
                JObject observation = payload["observation"] as JObject;
                JArray legalActions = payload["legal_actions"] as JArray;
                JObject context = payload["context"] as JObject ?? new JObject();

                if (string.IsNullOrWhiteSpace(kind))
                    return Failure("missing kind");
                if (observation == null)
                    return Failure("missing observation");
                if (legalActions == null || legalActions.Count == 0)
                    return Failure("missing legal_actions");

                LegalSummary legal = LegalSummary.From(kind, legalActions);
                StateMetrics state = StateMetrics.From(observation, player);
                var rows = new List<ScoredAction>();
                for (int i = 0; i < legalActions.Count; i++)
                {
                    JObject action = legalActions[i] as JObject;
                    if (action == null)
                        continue;
                    double raw = ScoreAction(kind, player, observation, action, i, legalActions, context, legal, state);
                    double heuristic = HeuristicScore(kind, player, observation, action, i, state);
                    double rule = RuleAdjustment(kind, Str(action["name"], "indexed"), legal, state);
                    double progressPenalty = ProgressGuardPenalty(kind, player, observation, action, legalActions, state);
                    double adjusted = modelWeight * raw + heuristicWeight * heuristic + ruleWeight * rule - progressPenalty;
                    rows.Add(new ScoredAction
                    {
                        Index = i,
                        Name = Str(action["name"], "indexed"),
                        ActionIndex = action["index"] == null ? -1 : (int)Num(action["index"]),
                        RawScore = raw,
                        HeuristicScore = heuristic,
                        RuleAdjustment = rule,
                        ProgressPenalty = progressPenalty,
                        AdjustedScore = adjusted
                    });
                }

                if (rows.Count == 0)
                    return Failure("no scoreable actions");

                rows.Sort((left, right) =>
                {
                    int scoreCompare = right.AdjustedScore.CompareTo(left.AdjustedScore);
                    return scoreCompare != 0 ? scoreCompare : left.Index.CompareTo(right.Index);
                });

                ScoredAction selected = rows[0];
                JObject selectedAction = legalActions[selected.Index] as JObject;
                if (selectedAction != null)
                    RecordProgressGuardChoice(kind, player, observation, selectedAction);
                var top = new JArray();
                foreach (ScoredAction row in rows.Take(5))
                {
                    top.Add(new JObject
                    {
                        ["index"] = row.Index,
                        ["name"] = row.Name,
                        ["raw_score"] = row.RawScore,
                        ["heuristic_score"] = row.HeuristicScore,
                        ["rule_adjustment"] = row.RuleAdjustment,
                        ["progress_penalty"] = row.ProgressPenalty,
                        ["adjusted_score"] = row.AdjustedScore,
                        ["action_index"] = row.ActionIndex >= 0 ? new JValue(row.ActionIndex) : JValue.CreateNull()
                    });
                }

                return new JObject
                {
                    ["ok"] = true,
                    ["index"] = selected.Index,
                    ["reason"] = "a35-quest",
                    ["raw_score"] = selected.RawScore,
                    ["adjusted_score"] = selected.AdjustedScore,
                    ["top"] = top
                };
            }

            private static double HeuristicScore(string kind, int player, JObject observation, JObject action, int actionIndex, StateMetrics state)
            {
                string name = Str(action["name"], "indexed");
                JObject card = VisibleActionCard(observation, action["card"] as JObject);
                double attack = Math.Max(0.0, Num(card?["attack"]));
                double defense = Math.Max(0.0, Num(card?["defense"]));
                double level = Math.Max(0.0, Num(card?["level"]));

                if (kind == "select_idle")
                {
                    switch (name)
                    {
                        case "summon":
                            return 1000.0 + attack + defense * 0.05 - level;
                        case "special_summon":
                            return 950.0 + attack + defense * 0.05;
                        case "activate":
                            return 850.0;
                        case "to_battle_phase":
                            return 520.0 + (state.OppLp > 0.0 && state.Get("battle_damage_upper_bound") >= state.OppLp ? 5000.0 : 0.0) + 0.18 * state.Get("battle_damage_upper_bound");
                        case "set_monster":
                            return 500.0 + defense;
                        case "set_spell":
                            return 450.0;
                        case "repos":
                            return 100.0 + defense - attack;
                        case "to_end_phase":
                            return 0.0;
                    }
                }

                if (kind == "select_battle")
                {
                    switch (name)
                    {
                        case "attack":
                            return 1000.0 + attack;
                        case "activate":
                            return 850.0;
                        case "to_end_phase":
                            return 50.0;
                        case "to_main_phase_two":
                            return 25.0;
                    }
                }

                if (kind == "select_chain")
                    return name == "pass" ? 0.0 : 100.0;
                if (kind == "select_effect_yn" || kind == "select_yes_no")
                    return name == "yes" ? 250.0 : 0.0;
                if (kind == "select_card")
                    return CardSelectionHeuristic(player, card, action, actionIndex, state);
                if (kind == "select_position")
                    return PositionSelectionHeuristic(card, action, actionIndex);
                if (kind == "select_place")
                    return PlaceSelectionHeuristic(action, actionIndex);
                if (kind == "select_option")
                    return OptionSelectionHeuristic(action, actionIndex);
                return -actionIndex;
            }

            private static double CardSelectionHeuristic(int player, JObject card, JObject action, int actionIndex, StateMetrics state)
            {
                if (card == null)
                    return -actionIndex;

                int hint = (int)Num(action["hint"]);
                int controller = (int)Num(card["controller"]);
                int location = (int)Num(card["location"]);
                bool own = controller == player;
                bool opponent = controller == 1 - player;
                double value = CardPublicValue(card);
                double attack = Math.Max(0.0, Num(card["attack"]));
                double defense = Math.Max(0.0, Num(card["defense"]));
                double tieBreaker = -0.1 * actionIndex;

                if (hint == HintAttackTarget)
                    return opponent ? 1200.0 + value + attack * 0.20 - defense * 0.05 + tieBreaker : 100.0 - value + tieBreaker;

                if (hint == HintAddToHand || hint == HintSpSummon || hint == HintToField || hint == HintSet || hint == HintControl || hint == HintFaceup)
                {
                    double zoneBonus = location == LocationDeck || location == LocationExtra ? 250.0 : 0.0;
                    return (own ? 1200.0 : 650.0) + value + zoneBonus + tieBreaker;
                }

                if (hint == HintDestroy || hint == HintRemove || hint == HintReturnToHand || hint == HintToDeck || hint == HintDisable)
                {
                    if (opponent)
                        return 1300.0 + value + attack * 0.15 + defense * 0.03 + tieBreaker;
                    return 900.0 - value + tieBreaker;
                }

                if (hint == HintToGrave)
                {
                    if (opponent)
                        return 1250.0 + value + tieBreaker;
                    if (location == LocationDeck)
                        return 900.0 + GraveSetupValue(card) + tieBreaker;
                    return 900.0 - value + GraveSetupValue(card) * 0.20 + tieBreaker;
                }

                if (hint == HintRelease || hint == HintDiscard || hint == HintFusionMaterial || hint == HintSynchroMaterial || hint == HintXyzMaterial || hint == HintLinkMaterial || hint == HintRemoveXyz)
                {
                    if (opponent)
                        return 1100.0 + value + tieBreaker;
                    double materialUtility = IsExtraOrRitual(card) ? -250.0 : 0.0;
                    return 1000.0 - value + materialUtility + tieBreaker;
                }

                if (hint == HintEquip)
                    return own ? 850.0 + value + attack * 0.10 + tieBreaker : 500.0 + value * 0.40 + tieBreaker;

                if (opponent)
                    return 700.0 + value + tieBreaker;
                return 650.0 + value * 0.35 + tieBreaker;
            }

            private static double CardPublicValue(JObject card)
            {
                if (card == null || IsKnownFalse(card))
                    return 300.0;
                int type = (int)Num(card["type"]);
                double attack = Math.Max(0.0, Num(card["attack"]));
                double defense = Math.Max(0.0, Num(card["defense"]));
                double level = Math.Max(0.0, Num(card["level"]));
                double value = 100.0 + attack * 0.22 + defense * 0.06 + level * 18.0;
                if ((type & TypeMonster) != 0)
                {
                    value += 140.0;
                    if ((type & TypeEffect) != 0) value += 180.0;
                    if ((type & TypeTuner) != 0) value += 80.0;
                    if (IsExtraOrRitual(card)) value += 260.0;
                }
                if ((type & TypeSpell) != 0)
                {
                    value += 380.0;
                    if ((type & TypeQuickplay) != 0) value += 160.0;
                    if ((type & TypeField) != 0) value += 120.0;
                    if ((type & TypeEquip) != 0) value += 80.0;
                }
                if ((type & TypeTrap) != 0)
                {
                    value += 320.0;
                    if ((type & TypeCounter) != 0) value += 180.0;
                    if ((type & TypeContinuous) != 0) value += 100.0;
                }
                return value;
            }

            private static double GraveSetupValue(JObject card)
            {
                int type = (int)Num(card["type"]);
                double value = 0.0;
                if ((type & TypeMonster) != 0) value += 220.0;
                if ((type & TypeEffect) != 0) value += 120.0;
                if ((type & TypeSpell) != 0 || (type & TypeTrap) != 0) value += 80.0;
                return value;
            }

            private static bool IsExtraOrRitual(JObject card)
            {
                int type = (int)Num(card?["type"]);
                return (type & (TypeRitual | TypeFusion | TypeSynchro | TypeXyz | TypeLink)) != 0;
            }

            private static double PositionSelectionHeuristic(JObject card, JObject action, int actionIndex)
            {
                int position = (int)Num(action["position"]);
                int type = (int)Num(card?["type"]);
                double attack = Math.Max(0.0, Num(card?["attack"]));
                double defense = Math.Max(0.0, Num(card?["defense"]));
                double tieBreaker = -0.1 * actionIndex;

                if ((type & TypeLink) != 0)
                    return (position & PosFaceupAttack) != 0 ? 1500.0 + attack + tieBreaker : 0.0 + tieBreaker;
                if ((position & PosFaceupAttack) != 0)
                    return 1000.0 + attack + (attack >= defense ? 120.0 : 0.0) + tieBreaker;
                if ((position & PosFaceupDefense) != 0)
                    return 850.0 + defense + (defense > attack ? 120.0 : 0.0) + tieBreaker;
                if ((position & PosFacedownDefense) != 0)
                    return 650.0 + defense + tieBreaker;
                if ((position & PosFacedownAttack) != 0)
                    return 150.0 + attack * 0.20 + tieBreaker;
                return tieBreaker;
            }

            private static double PlaceSelectionHeuristic(JObject action, int actionIndex)
            {
                int zone = (int)Num(action["zone_index"]);
                if (zone < 0)
                    return -actionIndex;
                double centerPreference = 100.0 - Math.Abs(zone - 2) * 6.0;
                return centerPreference - actionIndex * 0.05;
            }

            private static double OptionSelectionHeuristic(JObject action, int actionIndex)
            {
                double option = Num(action["option"]);
                double optionPreference = option > 0 ? Math.Min(200.0, option / 8.0) : 0.0;
                return 100.0 + optionPreference - actionIndex * 2.0;
            }

            private double ProgressGuardPenalty(string kind, int player, JObject observation, JObject action, JArray legalActions, StateMetrics state)
            {
                if (!progressGuard || legalActions == null || legalActions.Count <= 1 || (kind != "select_idle" && kind != "select_battle"))
                    return 0.0;

                string name = Str(action["name"]);
                string stateKey = ProgressStateKey(player, observation);
                string actionKey = ProgressActionKey(kind, player, observation, action);
                double penalty = 0.0;

                lock (progressSync)
                {
                    if (name != "pass" && name != "to_end_phase" && name != "to_main_phase_two" && name != "to_battle_phase")
                    {
                        int repeatCount;
                        if (progressGuardCounts.TryGetValue(kind + "|" + stateKey + "|" + actionKey, out repeatCount) && repeatCount > 0)
                            penalty += Math.Min(repeatStatePenaltyCap, repeatStatePenalty * repeatCount);
                    }

                    if (kind == "select_idle" && (name == "set_spell" || name == "set_monster" || name == "repos"))
                    {
                        int repeatCount;
                        if (actionRepeatCounts.TryGetValue(kind + "|" + actionKey, out repeatCount) && repeatCount > 0)
                            penalty += Math.Min(nonProgressRepeatPenaltyCap, nonProgressRepeatPenalty * repeatCount);
                    }
                }

                if (kind == "select_idle" && name == "set_spell" && state.Get("own_spell_count") >= 5.0 && HasPhaseEscape(legalActions))
                    penalty += crowdedSetSpellPenalty;
                return penalty;
            }

            private void RecordProgressGuardChoice(string kind, int player, JObject observation, JObject action)
            {
                if (!progressGuard || action == null || (kind != "select_idle" && kind != "select_battle"))
                    return;

                string stateKey = ProgressStateKey(player, observation);
                string actionKey = ProgressActionKey(kind, player, observation, action);
                lock (progressSync)
                {
                    IncrementBounded(progressGuardCounts, kind + "|" + stateKey + "|" + actionKey);
                    IncrementBounded(actionRepeatCounts, kind + "|" + actionKey);
                }
            }

            private static void IncrementBounded(Dictionary<string, int> target, string key)
            {
                int count;
                target[key] = target.TryGetValue(key, out count) ? count + 1 : 1;
                if (target.Count > 4096)
                {
                    foreach (string oldKey in target.Keys.Take(1024).ToList())
                        target.Remove(oldKey);
                }
            }

            private static bool HasPhaseEscape(JArray legalActions)
            {
                foreach (JObject action in legalActions.OfType<JObject>())
                {
                    string name = Str(action["name"]);
                    if (name == "to_battle_phase" || name == "to_end_phase")
                        return true;
                }
                return false;
            }

            private static string ProgressStateKey(int player, JObject observation)
            {
                var parts = new List<string>
                {
                    "p=" + player,
                    "turn=" + (int)Num(observation["turn"]),
                    "phase=" + (int)Num(observation["phase"]),
                    "cp=" + (int)Num(observation["current_player"])
                };
                JArray lifePoints = observation["life_points"] as JArray;
                if (lifePoints != null && lifePoints.Count >= 2)
                    parts.Add("lp=" + (int)(Num(lifePoints[0]) / 500.0) + ":" + (int)(Num(lifePoints[1]) / 500.0));

                JObject counts = observation["counts"] as JObject;
                if (counts != null)
                {
                    foreach (int side in new[] { player, 1 - player })
                    {
                        JObject sideCounts = counts[side.ToString()] as JObject;
                        if (sideCounts == null)
                            continue;
                        parts.Add("c" + side + "=" + string.Join(",", Zones.Select(zone => zone + ":" + (int)Num(sideCounts[zone]))));
                    }
                }
                return string.Join("|", parts);
            }

            private static string ProgressActionKey(string kind, int player, JObject observation, JObject action)
            {
                var parts = new List<string>
                {
                    "k=" + kind,
                    "name=" + Str(action["name"], "indexed"),
                    "idx=" + Str(action["index"]),
                    "pos=" + Str(action["position"])
                };
                JObject card = VisibleActionCard(observation, action["card"] as JObject);
                if (card != null)
                {
                    string controller = (int)Num(card["controller"]) == player ? "own" : "opp";
                    parts.Add("card=" + string.Join(":", new[]
                    {
                        controller,
                        ((int)Num(card["location"])).ToString(CultureInfo.InvariantCulture),
                        ((int)Num(card["sequence"])).ToString(CultureInfo.InvariantCulture),
                        ((int)Num(card["type"])).ToString(CultureInfo.InvariantCulture),
                        ((int)(Math.Max(0.0, Num(card["attack"])) / 500.0)).ToString(CultureInfo.InvariantCulture),
                        ((int)(Math.Max(0.0, Num(card["defense"])) / 500.0)).ToString(CultureInfo.InvariantCulture),
                        ((int)Num(card["level"])).ToString(CultureInfo.InvariantCulture)
                    }));
                }
                return string.Join("|", parts);
            }

            private static double RuleAdjustment(string kind, string name, LegalSummary legal, StateMetrics state)
            {
                double adjustment = 0.0;

                if (kind == "select_idle")
                {
                    if (name == "to_end_phase")
                    {
                        if (legal.GetBool("has_development"))
                            adjustment -= 1.20;
                        if (legal.GetBool("has_battle_phase") && state.Get("battle_damage_upper_bound") > 0)
                            adjustment -= 1.00;
                        if (state.Get("public_lethal") > 0 || state.Get("near_lethal") > 0)
                            adjustment -= 2.00;
                    }
                    else if (name == "to_battle_phase")
                    {
                        if (state.Get("battle_damage_upper_bound") > 0)
                            adjustment += 0.45;
                        if (state.Get("public_lethal") > 0)
                            adjustment += 1.20;
                    }
                    else if (name == "summon" || name == "special_summon" || name == "set_monster")
                    {
                        if (state.Get("own_monster_count") <= 0)
                            adjustment += 0.50;
                        if (legal.GetBool("has_end_phase"))
                            adjustment += 0.25;
                    }
                    else if (name == "activate" || name == "set_spell")
                    {
                        if (legal.GetBool("has_end_phase"))
                            adjustment += 0.18;
                    }
                }
                else if (kind == "select_battle")
                {
                    if ((name == "to_end_phase" || name == "to_main_phase_two") && legal.GetBool("has_attack"))
                        adjustment -= 1.20;
                    if (name == "attack")
                    {
                        adjustment += 0.55;
                        if (state.Get("public_lethal") > 0)
                            adjustment += 1.20;
                    }
                }

                return adjustment;
            }

            private double ScoreAction(
                string kind,
                int player,
                JObject observation,
                JObject action,
                int actionIndex,
                JArray legalActions,
                JObject context,
                LegalSummary legal,
                StateMetrics state)
            {
                var score = new FeatureScore(weights);
                score.Add("bias");
                score.Add("kind=" + kind);
                score.AddValue("action.index", actionIndex / 16.0);

                string name = Str(action["name"], "indexed");
                string[] groups = ActionGroups(name);
                AddActionNameFeatures(score, kind, name, groups);
                AddContextFeatures(score, context);
                AddLegalActionFeatures(score, legal);
                AddObservationFeatures(score, observation, player, state);
                JObject card = VisibleActionCard(observation, action["card"] as JObject);
                AddCardFeatures(score, card, "action.card", player);
                AddActionStateInteractions(score, kind, name, groups, state, legal, card);
                return score.Value;
            }

            private static void AddActionNameFeatures(FeatureScore score, string kind, string name, string[] groups)
            {
                score.Add("action.name=" + name);
                score.Add("kind_action=" + kind + ":" + name);
                foreach (string group in groups)
                {
                    score.Add("action.group=" + group);
                    score.Add("kind_group=" + kind + ":" + group);
                }
            }

            private static string[] ActionGroups(string name)
            {
                switch (name)
                {
                    case "summon":
                    case "set_monster":
                    case "special_summon":
                    case "repos":
                        return new[] { "monster_action", name };
                    case "set_spell":
                    case "activate":
                        return new[] { "spell_trap_action", name };
                    case "to_battle_phase":
                    case "to_main_phase_two":
                    case "to_end_phase":
                        return new[] { "phase_change", name };
                    case "attack":
                        return new[] { "battle_action", "attack" };
                    case "yes":
                    case "no":
                    case "pass":
                    case "cancel":
                    case "finish":
                        return new[] { "response_control", name };
                    case "select_card":
                        return new[] { "selector", "card_selector" };
                    case "select_option":
                        return new[] { "selector", "option_selector" };
                    case "select_place":
                        return new[] { "selector", "place_selector" };
                    case "select_position":
                    case "faceup_attack":
                    case "faceup_defense":
                    case "facedown_attack":
                    case "facedown_defense":
                        return new[] { "selector", "position_selector", name };
                    case "indexed":
                        return new[] { "indexed" };
                    default:
                        return new[] { "other", name };
                }
            }

            private static void AddContextFeatures(FeatureScore score, JObject context)
            {
                if (context == null)
                    return;
                foreach (string key in new[] { "forced", "finishable", "cancelable", "prefer_opponent", "battle_target", "battle_attack_direct" })
                {
                    JToken token = context[key];
                    if (token != null)
                        score.Add("ctx." + key + "=" + Bool(token));
                }
                AddContextValue(score, context, "candidate_count", 16.0);
                AddContextValue(score, context, "minimum", 8.0);
                AddContextValue(score, context, "maximum", 8.0);
                AddContextValue(score, context, "selected_count", 8.0);
                AddContextValue(score, context, "mandatory_count", 8.0);
                AddContextValue(score, context, "optional_count", 8.0);
                AddContextValue(score, context, "decision_index", 256.0);
            }

            private static void AddContextValue(FeatureScore score, JObject context, string key, double scale)
            {
                if (context[key] != null)
                    score.AddValue("ctx." + key, Num(context[key]) / scale);
            }

            private static void AddLegalActionFeatures(FeatureScore score, LegalSummary legal)
            {
                foreach (string key in legal.BoolKeys)
                    if (legal.GetBool(key))
                        score.Add("ctx." + key);
                score.AddValue("ctx.candidate_count", legal.CandidateCount / 16.0);
                score.Add("ctx.candidate_count.bucket=" + Bucket(legal.CandidateCount, 4.0, 8));
            }

            private static void AddObservationFeatures(FeatureScore score, JObject observation, int player, StateMetrics state)
            {
                int currentPlayer = (int)Num(observation["current_player"]);
                score.Add(currentPlayer == player ? "is_turn_player" : "is_non_turn_player");
                score.Add("phase=" + (int)Num(observation["phase"]));
                score.AddValue("turn", Num(observation["turn"]) / 32.0);

                score.AddValue("own.lp", state.OwnLp / 8000.0);
                score.AddValue("opp.lp", state.OppLp / 8000.0);
                score.AddValue("lp.diff", state.LpDelta / 8000.0);
                score.Add("own.lp.bucket=" + Bucket(state.OwnLp, 1000.0, 8));
                score.Add("opp.lp.bucket=" + Bucket(state.OppLp, 1000.0, 8));
                if (state.OppLp > 0 && state.OppLp <= 2400)
                    score.Add("opp.near_lethal");
                if (state.OwnLp > 0 && state.OwnLp <= 2400)
                    score.Add("own.near_loss");

                foreach (string label in new[] { "own", "opp" })
                {
                    foreach (string zone in Zones)
                    {
                        double count = state.Get(label + "_" + zone + "_count");
                        score.AddValue(label + "." + zone + ".count", count / ZoneScale(zone));
                        score.Add(label + "." + zone + ".bucket=" + Bucket(count, ZoneBucketSize(zone), 8));
                    }
                }

                AddVisibleZoneFeatures(score, observation, player, "own", player);
                AddVisibleZoneFeatures(score, observation, player, "opp", 1 - player);
                AddPublicMetricFeatures(score, state);
            }

            private static void AddPublicMetricFeatures(FeatureScore score, StateMetrics state)
            {
                score.Add("plan_mode=" + state.PlanMode);
                score.AddValue("state.own_live_cards", state.Get("own_live_cards") / 12.0);
                score.AddValue("state.opp_live_cards", state.Get("opp_live_cards") / 12.0);
                score.AddValue("state.live_card_delta", state.Get("live_card_delta") / 10.0);
                score.AddValue("state.interruption_margin", state.Get("interruption_margin") / 5000.0);
                score.AddValue("state.tempo_margin", state.Get("tempo_margin") / 10.0);
                score.AddValue("state.lethal_pressure", state.Get("lethal_pressure") / 10000.0);
                score.AddValue("state.lethal_margin", state.Get("lethal_margin") / 10000.0);
                score.AddValue("state.opponent_next_turn_risk", state.Get("opponent_next_turn_risk") / 10000.0);
                score.AddValue("state.equivalent_resource_margin", state.Get("equivalent_resource_margin") / 10000.0);
                score.AddValue("state.battle_damage_upper_bound", state.Get("battle_damage_upper_bound") / 8000.0);
                score.AddValue("state.battle_hidden_hazard", state.Get("battle_hidden_hazard") / 8.0);
                score.AddValue("state.own_backrow_hidden", state.Get("own_backrow_hidden") / 8.0);
                score.AddValue("state.opp_backrow_hidden", state.Get("opp_backrow_hidden") / 8.0);
                score.AddValue("state.own_facedown_monsters", state.Get("own_facedown_monsters") / 7.0);
                score.AddValue("state.opp_facedown_monsters", state.Get("opp_facedown_monsters") / 7.0);
                if (state.Get("public_lethal") > 0)
                    score.Add("battle.public_lethal");
                if (state.Get("near_lethal") > 0)
                    score.Add("battle.near_lethal");
                if (state.Get("direct_attack_open") > 0)
                    score.Add("battle.direct_attack_open");
            }

            private static void AddVisibleZoneFeatures(FeatureScore score, JObject observation, int perspective, string label, int side)
            {
                JObject zones = observation["visible_cards"]?[side.ToString()] as JObject;
                if (zones == null)
                    return;

                double totalAttack = 0.0;
                double totalDefense = 0.0;
                foreach (string zone in new[] { "hand", "monster", "spell", "grave", "removed", "extra" })
                {
                    JArray cards = zones[zone] as JArray;
                    if (cards == null)
                        continue;

                    var known = cards.OfType<JObject>().Where(card => !IsKnownFalse(card)).ToList();
                    score.AddValue(label + "." + zone + ".visible", cards.Count / ZoneScale(zone));
                    score.AddValue(label + "." + zone + ".known", known.Count / ZoneScale(zone));
                    double zoneAttack = known.Sum(card => Math.Max(0.0, Num(card["attack"])));
                    double zoneDefense = known.Sum(card => Math.Max(0.0, Num(card["defense"])));
                    score.AddValue(label + "." + zone + ".attack_sum", zoneAttack / 10000.0);
                    score.AddValue(label + "." + zone + ".defense_sum", zoneDefense / 10000.0);
                    score.AddValue(label + "." + zone + ".max_attack", known.Count == 0 ? 0.0 : known.Max(card => Num(card["attack"])) / 5000.0);
                    if (zone == "monster")
                    {
                        totalAttack += zoneAttack;
                        totalDefense += zoneDefense;
                    }
                    foreach (JObject card in known)
                    {
                        AddCardTypeFeatures(score, (int)Num(card["type"]), label + "." + zone + ".card");
                        AddCardPositionFeatures(score, (int)Num(card["position"]), label + "." + zone + ".card");
                    }
                }
                score.AddValue(label + ".monster.attack_total", totalAttack / 10000.0);
                score.AddValue(label + ".monster.defense_total", totalDefense / 10000.0);
            }

            private static void AddCardFeatures(FeatureScore score, JObject card, string prefix, int perspective)
            {
                if (card == null)
                {
                    score.Add(prefix + ".missing");
                    return;
                }
                int controller = (int)Num(card["controller"]);
                score.Add(prefix + ".controller=" + (controller == perspective ? "own" : "opp"));
                int location = (int)Num(card["location"]);
                int position = (int)Num(card["position"]);
                score.Add(prefix + ".location=" + location);
                score.Add(prefix + ".zone=" + ZoneName(location));
                score.Add(prefix + ".known=" + (!IsKnownFalse(card)));
                score.AddValue(prefix + ".sequence", Num(card["sequence"]) / 8.0);
                score.AddValue(prefix + ".extra", Num(card["extra"]) / 65536.0);
                score.AddValue(prefix + ".level", Num(card["level"]) / 12.0);
                score.AddValue(prefix + ".attack", Math.Max(0.0, Num(card["attack"])) / 5000.0);
                score.AddValue(prefix + ".defense", Math.Max(0.0, Num(card["defense"])) / 5000.0);
                AddCardTypeFeatures(score, (int)Num(card["type"]), prefix);
                AddCardPositionFeatures(score, position, prefix);
            }

            private static void AddActionStateInteractions(
                FeatureScore score,
                string kind,
                string name,
                string[] groups,
                StateMetrics state,
                LegalSummary legal,
                JObject actionCard)
            {
                var prefixes = new List<string> { "ix.kind=" + kind, "ix.action=" + name };
                prefixes.AddRange(groups.Select(group => "ix.group=" + group));

                int phase = (int)state.Get("phase");
                int turnBucket = Bucket(state.Get("turn"), 2.0, 8);
                string lpDeltaBucket = SignedBucket(state.Get("lp_delta"), 1000.0, 8);
                string boardDeltaBucket = SignedBucket(state.Get("board_count_delta"), 1.0, 7);
                string handDeltaBucket = SignedBucket(state.Get("hand_count_delta"), 1.0, 7);
                string attackDeltaBucket = SignedBucket(state.Get("monster_attack_delta"), 1000.0, 8);
                string liveDeltaBucket = SignedBucket(state.Get("live_card_delta"), 1.0, 8);
                string lethalBucket = SignedBucket(state.Get("lethal_pressure"), 2000.0, 8);
                int riskBucket = Bucket(state.Get("opponent_next_turn_risk"), 1500.0, 8);
                double ownMonsters = state.Get("own_monster_count");
                double oppMonsters = state.Get("opp_monster_count");
                double ownSpells = state.Get("own_spell_count");
                double oppLp = state.Get("opp_lp");
                double ownLp = state.Get("own_lp");
                double actionAttack = actionCard == null ? 0.0 : Math.Max(0.0, Num(actionCard["attack"]));
                double actionDefense = actionCard == null ? 0.0 : Math.Max(0.0, Num(actionCard["defense"]));
                double damageBound = Math.Max(0.0, state.Get("battle_damage_upper_bound"));
                bool publicLethal = state.Get("public_lethal") > 0;
                bool nearLethal = state.Get("near_lethal") > 0;
                bool directAttackOpen = state.Get("direct_attack_open") > 0;
                double hiddenHazard = state.Get("battle_hidden_hazard");

                foreach (string prefix in prefixes)
                {
                    score.Add(prefix + "|phase=" + phase);
                    score.Add(prefix + "|turn.bucket=" + turnBucket);
                    score.Add(prefix + "|plan_mode=" + state.PlanMode);
                    score.Add(prefix + "|lp_delta.bucket=" + lpDeltaBucket);
                    score.Add(prefix + "|board_delta.bucket=" + boardDeltaBucket);
                    score.Add(prefix + "|hand_delta.bucket=" + handDeltaBucket);
                    score.Add(prefix + "|attack_delta.bucket=" + attackDeltaBucket);
                    score.Add(prefix + "|live_delta.bucket=" + liveDeltaBucket);
                    score.Add(prefix + "|lethal_pressure.bucket=" + lethalBucket);
                    score.Add(prefix + "|opponent_next_turn_risk.bucket=" + riskBucket);
                    score.AddValue(prefix + "|lp_delta", state.Get("lp_delta") / 8000.0);
                    score.AddValue(prefix + "|board_delta", state.Get("board_count_delta") / 10.0);
                    score.AddValue(prefix + "|hand_delta", state.Get("hand_count_delta") / 10.0);
                    score.AddValue(prefix + "|live_delta", state.Get("live_card_delta") / 10.0);
                    score.AddValue(prefix + "|interruption_margin", state.Get("interruption_margin") / 5000.0);
                    score.AddValue(prefix + "|tempo_margin", state.Get("tempo_margin") / 10.0);
                    score.AddValue(prefix + "|own_monsters", ownMonsters / 7.0);
                    score.AddValue(prefix + "|opp_monsters", oppMonsters / 7.0);
                    score.AddValue(prefix + "|own_spells", ownSpells / 8.0);
                    score.AddValue(prefix + "|battle_damage_upper_bound", damageBound / 8000.0);
                    score.AddValue(prefix + "|battle_hidden_hazard", hiddenHazard / 8.0);
                    if (ownMonsters <= 0)
                        score.Add(prefix + "|own_board_empty");
                    if (oppMonsters <= 0)
                        score.Add(prefix + "|opp_board_empty");
                    if (publicLethal)
                        score.Add(prefix + "|battle.public_lethal");
                    if (nearLethal)
                        score.Add(prefix + "|battle.near_lethal");
                    if (directAttackOpen)
                        score.Add(prefix + "|battle.direct_attack_open");
                    if (oppLp <= 2400)
                        score.Add(prefix + "|opp_near_lethal");
                    if (ownLp <= 2400)
                        score.Add(prefix + "|own_near_loss");
                    if (actionAttack > 0)
                        score.AddValue(prefix + "|action_attack", actionAttack / 5000.0);
                    if (actionDefense > 0)
                        score.AddValue(prefix + "|action_defense", actionDefense / 5000.0);
                    AddActionLegalInteractions(score, prefix, legal);
                }

                if (groups.Contains("battle_action") || name == "to_battle_phase")
                {
                    score.AddValue("battle.potential_damage", damageBound / 8000.0);
                    if (publicLethal)
                    {
                        score.Add("battle.potential_lethal");
                        score.Add("battle.public_lethal.root");
                        score.Add("kind_action=" + kind + ":" + name + "|potential_lethal");
                    }
                    if (nearLethal)
                        score.Add("kind_action=" + kind + ":" + name + "|near_lethal");
                    if (directAttackOpen)
                        score.Add("kind_action=" + kind + ":" + name + "|direct_attack_open");
                }
                if (name == "to_end_phase")
                {
                    if (state.Get("own_hand_count") > 0 || state.Get("own_monster_count") > 0)
                        score.Add("end_with_resources");
                    if (state.Get("opp_monster_count") <= 0 && state.Get("own_monster_count") > 0)
                        score.Add("end_before_open_attack");
                }
            }

            private static void AddActionLegalInteractions(FeatureScore score, string prefix, LegalSummary legal)
            {
                foreach (string key in new[] { "has_development", "has_summon", "has_special_summon", "has_activate", "has_battle_phase", "has_attack", "has_non_cancel", "has_non_pass", "has_non_response" })
                {
                    if (legal.GetBool(key))
                        score.Add(prefix + "|ctx." + key);
                }
                score.AddValue(prefix + "|ctx.candidate_count", legal.CandidateCount / 16.0);
            }

            private static void AddCardTypeFeatures(FeatureScore score, int cardType, string prefix)
            {
                if (cardType == 0)
                {
                    score.Add(prefix + ".type=unknown");
                    return;
                }
                if ((cardType & TypeMonster) != 0)
                {
                    score.Add(prefix + ".type=monster");
                    if ((cardType & TypeEffect) != 0) score.Add(prefix + ".monster=effect");
                    if ((cardType & TypeNormal) != 0 && (cardType & TypeEffect) == 0) score.Add(prefix + ".monster=normal");
                    if ((cardType & TypeTuner) != 0) score.Add(prefix + ".monster=tuner");
                    if ((cardType & TypePendulum) != 0) score.Add(prefix + ".monster=pendulum");
                    if ((cardType & TypeRitual) != 0) score.Add(prefix + ".monster=ritual");
                    if ((cardType & TypeFusion) != 0) score.Add(prefix + ".monster=fusion");
                    if ((cardType & TypeSynchro) != 0) score.Add(prefix + ".monster=synchro");
                    if ((cardType & TypeXyz) != 0) score.Add(prefix + ".monster=xyz");
                    if ((cardType & TypeLink) != 0) score.Add(prefix + ".monster=link");
                }
                if ((cardType & TypeSpell) != 0)
                {
                    score.Add(prefix + ".type=spell");
                    if ((cardType & TypeQuickplay) != 0) score.Add(prefix + ".spell=quick_play");
                    if ((cardType & TypeContinuous) != 0) score.Add(prefix + ".spell=continuous");
                    if ((cardType & TypeEquip) != 0) score.Add(prefix + ".spell=equip");
                    if ((cardType & TypeField) != 0) score.Add(prefix + ".spell=field");
                    if ((cardType & TypeNormal) != 0) score.Add(prefix + ".spell=normal");
                }
                if ((cardType & TypeTrap) != 0)
                {
                    score.Add(prefix + ".type=trap");
                    if ((cardType & TypeCounter) != 0) score.Add(prefix + ".trap=counter");
                    if ((cardType & TypeContinuous) != 0) score.Add(prefix + ".trap=continuous");
                    if ((cardType & TypeNormal) != 0) score.Add(prefix + ".trap=normal");
                }
                if ((cardType & (TypeRitual | TypeFusion | TypeSynchro | TypeXyz | TypeLink)) != 0)
                    score.Add(prefix + ".type=extra_or_ritual");
                if ((cardType & TypeXyz) != 0)
                    score.Add(prefix + ".type=xyz");
                if ((cardType & TypeLink) != 0)
                    score.Add(prefix + ".type=link");
            }

            private static void AddCardPositionFeatures(FeatureScore score, int position, string prefix)
            {
                if ((position & PosFaceupAttack) != 0) score.Add(prefix + ".position=faceup_attack");
                if ((position & PosFaceupDefense) != 0) score.Add(prefix + ".position=faceup_defense");
                if ((position & PosFacedownAttack) != 0) score.Add(prefix + ".position=facedown_attack");
                if ((position & PosFacedownDefense) != 0) score.Add(prefix + ".position=facedown_defense");
            }

            private static JObject VisibleActionCard(JObject observation, JObject actionCard)
            {
                if (actionCard == null)
                    return null;
                JObject visible = observation["visible_cards"] as JObject;
                if (visible == null)
                    return actionCard;
                string controller = Str(actionCard["controller"]);
                double location = Num(actionCard["location"]);
                double sequence = Num(actionCard["sequence"]);
                JObject zones = visible[controller] as JObject;
                if (zones == null)
                    return actionCard;
                foreach (JProperty zone in zones.Properties())
                {
                    JArray cards = zone.Value as JArray;
                    if (cards == null)
                        continue;
                    foreach (JObject card in cards.OfType<JObject>())
                    {
                        if (Num(card["location"]) == location && Num(card["sequence"]) == sequence)
                        {
                            JObject merged = (JObject)actionCard.DeepClone();
                            merged.Merge(card, new JsonMergeSettings { MergeArrayHandling = MergeArrayHandling.Replace });
                            return merged;
                        }
                    }
                }
                return actionCard;
            }

            public static string ResolveModelPathForRuntime(string path)
            {
                if (string.IsNullOrWhiteSpace(path))
                    path = DefaultModelPath;
                path = path.Trim().Trim('"').Trim('\'');
                if (Path.IsPathRooted(path))
                    return path;

                foreach (string root in CandidateModelRoots())
                {
                    if (string.IsNullOrWhiteSpace(root))
                        continue;
                    string candidate = Path.Combine(root, path);
                    if (File.Exists(candidate))
                        return candidate;
                }

                string cwd = Directory.GetCurrentDirectory();
                return Path.Combine(string.IsNullOrWhiteSpace(cwd) ? Application.persistentDataPath : cwd, path);
            }

            private static IEnumerable<string> CandidateModelRoots()
            {
                if (!string.IsNullOrWhiteSpace(Application.persistentDataPath))
                    yield return Application.persistentDataPath;

                string cwd = null;
                try { cwd = Directory.GetCurrentDirectory(); } catch { }
                if (!string.IsNullOrWhiteSpace(cwd))
                    yield return cwd;

                if (!string.IsNullOrWhiteSpace(Application.dataPath))
                    yield return Application.dataPath;
            }

            private static JObject Failure(string reason)
            {
                return A35QuestDecisionServer.Failure(reason);
            }

            private static string ZoneName(int location)
            {
                switch (location)
                {
                    case LocationDeck: return "deck";
                    case LocationHand: return "hand";
                    case LocationMonster: return "field_monster";
                    case LocationSpell: return "field_spell";
                    case LocationGrave: return "grave";
                    case LocationRemoved: return "banished";
                    case LocationExtra: return "extra";
                    default: return location.ToString();
                }
            }

            private static double ZoneScale(string zone)
            {
                switch (zone)
                {
                    case "deck": return 60.0;
                    case "hand": return 20.0;
                    case "monster": return 7.0;
                    case "spell": return 8.0;
                    case "grave": return 60.0;
                    case "removed": return 60.0;
                    case "extra": return 15.0;
                    default: return 10.0;
                }
            }

            private static double ZoneBucketSize(string zone)
            {
                switch (zone)
                {
                    case "deck": return 10.0;
                    case "grave":
                    case "removed": return 5.0;
                    case "extra": return 3.0;
                    default: return 1.0;
                }
            }

            private static int Bucket(double value, double size, int maximum)
            {
                if (size <= 0)
                    return 0;
                return Math.Max(0, Math.Min(maximum, (int)Math.Floor(value / size)));
            }

            private static string SignedBucket(double value, double size, int maximum)
            {
                if (size <= 0)
                    return "0";
                int bucketed = Math.Max(-maximum, Math.Min(maximum, (int)(value / size)));
                if (bucketed > 0)
                    return "p" + bucketed;
                if (bucketed < 0)
                    return "n" + Math.Abs(bucketed);
                return "0";
            }

            private static bool IsKnownFalse(JObject card)
            {
                JToken token = card?["known"];
                return token != null && token.Type == JTokenType.Boolean && !token.Value<bool>();
            }

            private static bool Bool(JToken token)
            {
                if (token == null)
                    return false;
                if (token.Type == JTokenType.Boolean)
                    return token.Value<bool>();
                if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
                    return Num(token) != 0;
                return string.Equals(Str(token), "true", StringComparison.OrdinalIgnoreCase);
            }

            private static double Num(JToken token)
            {
                if (token == null)
                    return 0.0;
                if (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
                    return token.Value<double>();
                double parsed;
                return double.TryParse(Str(token), out parsed) ? parsed : 0.0;
            }

            private static string Str(JToken token, string defaultValue = "")
            {
                return token == null ? defaultValue : token.ToString();
            }

            private sealed class FeatureScore
            {
                private readonly Dictionary<string, double> weights;
                public double Value { get; private set; }

                public FeatureScore(Dictionary<string, double> weights)
                {
                    this.weights = weights;
                }

                public void Add(string name, double value = 1.0)
                {
                    double weight;
                    if (weights.TryGetValue(name, out weight))
                        Value += weight * value;
                }

                public void AddValue(string name, double value)
                {
                    if (value == 0.0 || double.IsNaN(value) || double.IsInfinity(value))
                        return;
                    Add(name, value);
                }
            }

            private sealed class LegalSummary
            {
                public readonly string[] BoolKeys =
                {
                    "has_development",
                    "has_summon",
                    "has_special_summon",
                    "has_activate",
                    "has_set_monster",
                    "has_set_spell",
                    "has_reposition",
                    "has_battle_phase",
                    "has_main_phase_two",
                    "has_end_phase",
                    "has_attack",
                    "has_phase_change",
                    "has_response",
                    "has_non_cancel",
                    "has_non_pass",
                    "has_non_response"
                };

                private readonly HashSet<string> trueKeys = new HashSet<string>(StringComparer.Ordinal);
                public int CandidateCount { get; private set; }

                public bool GetBool(string key)
                {
                    return trueKeys.Contains(key);
                }

                public static LegalSummary From(string kind, JArray actions)
                {
                    var result = new LegalSummary { CandidateCount = actions.Count };
                    var names = actions.OfType<JObject>().Select(action => Str(action["name"], "indexed")).ToList();
                    var set = new HashSet<string>(names, StringComparer.Ordinal);
                    Set(result, "has_development", names.Any(name => name == "summon" || name == "special_summon" || name == "set_monster" || name == "set_spell" || name == "activate"));
                    Set(result, "has_summon", set.Contains("summon"));
                    Set(result, "has_special_summon", set.Contains("special_summon"));
                    Set(result, "has_activate", set.Contains("activate"));
                    Set(result, "has_set_monster", set.Contains("set_monster"));
                    Set(result, "has_set_spell", set.Contains("set_spell"));
                    Set(result, "has_reposition", set.Contains("repos"));
                    Set(result, "has_battle_phase", set.Contains("to_battle_phase"));
                    Set(result, "has_main_phase_two", set.Contains("to_main_phase_two"));
                    Set(result, "has_end_phase", set.Contains("to_end_phase"));
                    Set(result, "has_attack", set.Contains("attack"));
                    Set(result, "has_phase_change", names.Any(name => name == "to_battle_phase" || name == "to_main_phase_two" || name == "to_end_phase"));
                    Set(result, "has_response", names.Any(name => name == "yes" || name == "no" || name == "pass" || name == "cancel" || name == "finish"));
                    Set(result, "has_non_cancel", names.Any(name => name != "cancel"));
                    Set(result, "has_non_pass", names.Any(name => name != "pass"));
                    Set(result, "has_non_response", names.Any(name => !(name == "yes" || name == "no" || name == "pass" || name == "cancel" || name == "finish")));
                    return result;
                }

                private static void Set(LegalSummary summary, string key, bool value)
                {
                    if (value)
                        summary.trueKeys.Add(key);
                }
            }

            private sealed class StateMetrics
            {
                private readonly Dictionary<string, double> values = new Dictionary<string, double>(StringComparer.Ordinal);
                public string PlanMode = "card_advantage";
                public double OwnLp => Get("own_lp");
                public double OppLp => Get("opp_lp");
                public double LpDelta => Get("lp_delta");

                public double Get(string key)
                {
                    double value;
                    return values.TryGetValue(key, out value) ? value : 0.0;
                }

                private void Set(string key, double value)
                {
                    values[key] = value;
                }

                public static StateMetrics From(JObject observation, int player)
                {
                    var result = new StateMetrics();
                    result.Set("phase", Num(observation["phase"]));
                    result.Set("turn", Num(observation["turn"]));
                    result.Set("current_player_relative", (int)Num(observation["current_player"]) == player ? 0 : 1);

                    JArray lp = observation["life_points"] as JArray;
                    double ownLp = lp != null && lp.Count > player ? Num(lp[player]) : 8000.0;
                    double oppLp = lp != null && lp.Count > 1 - player ? Num(lp[1 - player]) : 8000.0;
                    result.Set("own_lp", ownLp);
                    result.Set("opp_lp", oppLp);
                    result.Set("lp_delta", ownLp - oppLp);

                    AddCounts(result, observation, "own", player);
                    AddCounts(result, observation, "opp", 1 - player);
                    AddVisible(result, observation, "own", player);
                    AddVisible(result, observation, "opp", 1 - player);
                    result.Set("own_live_cards", result.Get("own_hand_count") + result.Get("own_monster_count") + result.Get("own_spell_count"));
                    result.Set("opp_live_cards", result.Get("opp_hand_count") + result.Get("opp_monster_count") + result.Get("opp_spell_count"));
                    result.Set("live_card_delta", result.Get("own_live_cards") - result.Get("opp_live_cards"));
                    result.Set("battle_damage_upper_bound", Math.Max(0.0, result.Get("own_monster_attack_total")));
                    result.Set("direct_attack_open", result.Get("opp_monster_count") <= 0 ? 1.0 : 0.0);
                    result.Set("public_lethal", oppLp > 0 && result.Get("battle_damage_upper_bound") >= oppLp ? 1.0 : 0.0);
                    result.Set("near_lethal", oppLp > 0 && result.Get("battle_damage_upper_bound") >= Math.Max(1200.0, oppLp * 0.70) ? 1.0 : 0.0);
                    result.Set("battle_hidden_hazard", result.Get("opp_backrow_hidden") + 0.7 * result.Get("opp_facedown_monsters"));
                    result.Set("lethal_pressure", result.Get("battle_damage_upper_bound") - oppLp);
                    result.Set("lethal_margin", result.Get("lethal_pressure"));
                    result.Set("tempo_margin", result.Get("own_live_cards") - result.Get("opp_live_cards"));
                    result.Set("interruption_margin", result.Get("own_spell_count") * 220.0 - result.Get("opp_spell_count") * 220.0);
                    result.Set("opponent_next_turn_risk", Math.Max(0.0, result.Get("opp_monster_attack_total") - ownLp));
                    result.Set("equivalent_resource_margin", result.Get("live_card_delta") * 650.0 + (result.Get("own_monster_attack_total") - result.Get("opp_monster_attack_total")) * 0.15);
                    AddDeltas(result);
                    return result;
                }

                private static void AddCounts(StateMetrics result, JObject observation, string label, int side)
                {
                    JObject sideCounts = observation["counts"]?[side.ToString()] as JObject;
                    foreach (string zone in Zones)
                        result.Set(label + "_" + zone + "_count", Num(sideCounts?[zone]));
                }

                private static void AddVisible(StateMetrics result, JObject observation, string label, int side)
                {
                    JObject zones = observation["visible_cards"]?[side.ToString()] as JObject;
                    if (zones == null)
                        return;
                    JArray monsters = zones["monster"] as JArray;
                    if (monsters != null)
                    {
                        var known = monsters.OfType<JObject>().Where(card => !IsKnownFalse(card)).ToList();
                        double attackTotal = known.Sum(card => Math.Max(0.0, Num(card["attack"])));
                        double defenseTotal = known.Sum(card => Math.Max(0.0, Num(card["defense"])));
                        result.Set(label + "_monster_attack_total", attackTotal);
                        result.Set(label + "_monster_max_attack", known.Count == 0 ? 0.0 : known.Max(card => Math.Max(0.0, Num(card["attack"]))));
                        result.Set(label + "_monster_defense_total", defenseTotal);
                        result.Set(label + "_facedown_monsters", monsters.OfType<JObject>().Count(card =>
                        {
                            int position = (int)Num(card["position"]);
                            return (position & (PosFacedownAttack | PosFacedownDefense)) != 0;
                        }));
                    }
                    JArray spells = zones["spell"] as JArray;
                    if (spells != null)
                    {
                        result.Set(label + "_backrow_hidden", spells.OfType<JObject>().Count(IsKnownFalse));
                        result.Set(label + "_backrow_known", spells.OfType<JObject>().Count(card => !IsKnownFalse(card)));
                    }
                }

                private static void AddDeltas(StateMetrics result)
                {
                    foreach (string zone in new[] { "hand", "monster", "spell", "grave", "removed", "extra" })
                        result.Set(zone + "_count_delta", result.Get("own_" + zone + "_count") - result.Get("opp_" + zone + "_count"));
                    result.Set("board_count_delta", result.Get("monster_count_delta") + result.Get("spell_count_delta"));
                    result.Set("monster_attack_delta", result.Get("own_monster_attack_total") - result.Get("opp_monster_attack_total"));
                }
            }

            private sealed class ScoredAction
            {
                public int Index;
                public string Name;
                public int ActionIndex;
                public double RawScore;
                public double HeuristicScore;
                public double RuleAdjustment;
                public double ProgressPenalty;
                public double AdjustedScore;
            }
        }
    }
}
