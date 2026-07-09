using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Percy;
using MDPro3.YGOSharp;
using GameMessage = MDPro3.YGOSharp.OCGWrapper.Enums.GameMessage;

namespace MDPro3
{
    public class PercyOCG
    {
        public static string HintInGame = Ygopro.HintInGame;

        public static bool godMode;

        private const int DefaultScriptBufferSize = 1024 * 256;
        private static string error = "Error occurred.";

        private static IntPtr _buffer;
        private static int _bufferSize;
        private static readonly HashSet<long> loggedQuestDebugCards = new HashSet<long>();
        private static readonly HashSet<string> loggedQuestDebugScripts = new HashSet<string>();

        private object locker = new object();

        public Ygopro ygopro;

        public PercyOCG()
        {
            if (_buffer == IntPtr.Zero)
            {
                _bufferSize = DefaultScriptBufferSize;
                _buffer = Marshal.AllocHGlobal(_bufferSize);
            }
            error = InterString.Get("YGOPro旧版的回放崩溃了！您可以选择使用永不崩溃的新版回放。");
            ygopro = new Ygopro(ReceiveHandler, CardHandler, ScriptHandler, ChatHandler);
            //ygopro.m_log = a => UnityEngine.Debug.Log(a);
        }
        private CardData CardHandler(long code)
        {
            var card = CardsManager.Get((int)code);
            LogQuestDebugCardData(code, card);
            var returnValue = new CardData
            {
                Code = card.Id,
                Alias = card.Alias,
                Attack = card.Attack,
                Attribute = card.Attribute,
                Defense = card.Defense,
                Level = card.Level,
                LScale = card.LScale,
                Race = card.Race,
                RScale = card.RScale,
                Type = card.Type,
                LinkMarker = card.LinkMarker
            };
            returnValue.ConvertLongToSetCode(card.Setcode);
            return returnValue;
        }

        private ScriptData ScriptHandler(string fileName)
        {
            byte[] content;
            ScriptData ret;
            ret.buffer = IntPtr.Zero;
            ret.len = 0;
            var fileName2 = NormalizeScriptPath(fileName);

            if (!string.IsNullOrEmpty(fileName)
                && (fileName.StartsWith(Program.puzzlePath) || fileName.StartsWith(Program.tempFolder)))
            {
                if (File.Exists(fileName))
                    return CreateScriptData(File.ReadAllBytes(fileName));
            }
            else
            {
                if (TryReadLooseScript(fileName2, out content))
                {
                    LogQuestDebugScriptRead(fileName2, "loose", content.Length);
                    return CreateScriptData(content);
                }

                foreach (var zip in ZipHelper.zips)
                    if (zip.ContainsEntry(fileName2))
                    {
                        var ms = new MemoryStream();
                        var e = zip[fileName2];
                        e.Extract(ms);
                        content = ms.ToArray();
                        LogQuestDebugScriptRead(fileName2, zip.Name, content.Length);
                        return CreateScriptData(content);
                    }
            }
            LogQuestDebugScriptRead(fileName2, "missing", 0);
            return ret;
        }

        private static string NormalizeScriptPath(string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
                return string.Empty;

            return fileName.Replace('\\', '/').TrimStart('.', '/');
        }

        private static bool TryReadLooseScript(string scriptPath, out byte[] content)
        {
            content = null;
            if (string.IsNullOrWhiteSpace(scriptPath))
                return false;

            var candidates = new List<string>
            {
                scriptPath,
                Path.Combine(Program.expansionsPath, scriptPath).Replace('\\', '/'),
                Program.expansionsPath + scriptPath.Replace('/', '\\')
            };

            foreach (var candidate in candidates)
            {
                if (string.IsNullOrWhiteSpace(candidate) || !File.Exists(candidate))
                    continue;

                content = File.ReadAllBytes(candidate);
                return true;
            }

            return false;
        }

        private static void LogQuestDebugCardData(long code, Card card)
        {
            if (!QuestRuntimeDebugSettings.EventLog && !QuestRuntimeDebugSettings.VerboseDiagnostics)
                return;
            if (!IsQuestDebugCardOfInterest(code) || !loggedQuestDebugCards.Add(code))
                return;

            UnityEngine.Debug.LogFormat(
                "Quest debug ocg card data: id={0}, name={1}, type={2}, setcode=0x{3:X}, level={4}, atk={5}, def={6}, link={7}",
                code,
                card == null ? "<missing>" : card.Name,
                card == null ? 0 : card.Type,
                card == null ? 0L : card.Setcode,
                card == null ? 0 : card.Level,
                card == null ? 0 : card.Attack,
                card == null ? 0 : card.Defense,
                card == null ? 0 : card.LinkMarker);
        }

        private static void LogQuestDebugScriptRead(string scriptPath, string source, int bytes)
        {
            if (!QuestRuntimeDebugSettings.EventLog && !QuestRuntimeDebugSettings.VerboseDiagnostics)
                return;
            if (!IsQuestDebugScriptOfInterest(scriptPath))
                return;

            var key = scriptPath + "|" + source;
            if (!loggedQuestDebugScripts.Add(key))
                return;

            UnityEngine.Debug.LogFormat(
                "Quest debug ocg script read: script={0}, source={1}, bytes={2}",
                scriptPath,
                source,
                bytes);
        }

        private static bool IsQuestDebugScriptOfInterest(string scriptPath)
        {
            if (string.IsNullOrWhiteSpace(scriptPath))
                return false;

            var name = Path.GetFileName(scriptPath);
            return string.Equals(name, "c100083.lua", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "c100352.lua", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "c99993.lua", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "c100397.lua", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "c100398.lua", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "c100399.lua", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "c100400.lua", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "c100401.lua", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsQuestDebugCardOfInterest(long code)
        {
            return code == 100083
                || code == 100352
                || code == 99993
                || code == 100397
                || code == 100398
                || code == 100399
                || code == 100400
                || code == 100401;
        }
        private static ScriptData CreateScriptData(byte[] content)
        {
            ScriptData ret;
            ret.buffer = IntPtr.Zero;
            ret.len = 0;
            if (content == null || content.Length == 0)
                return ret;

            EnsureScriptBuffer(content.Length);
            Marshal.Copy(content, 0, _buffer, content.Length);
            ret.buffer = _buffer;
            ret.len = content.Length;
            return ret;
        }

        private static void EnsureScriptBuffer(int requiredSize)
        {
            if (_buffer != IntPtr.Zero && _bufferSize >= requiredSize)
                return;

            if (_buffer != IntPtr.Zero)
                Marshal.FreeHGlobal(_buffer);

            _bufferSize = Math.Max(DefaultScriptBufferSize, requiredSize);
            _buffer = Marshal.AllocHGlobal(_bufferSize);
        }
        private void ChatHandler(string result)
        {
            var p = new BinaryMaster();
            p.writer.Write((byte)GameMessage.sibyl_chat);
            result = result.Replace("Error Occurred.", error);
            //p.writer.WriteUnicode(result, result.Length + 1);
            ReceiveHandler(p.Get());
        }

        private void ReceiveHandler(byte[] buffer)
        {
            var bufferR = new byte[buffer.Length + 1];
            bufferR[0] = 1;
            buffer.CopyTo(bufferR, 1);
            TcpHelper.AddDateJumoLine(bufferR);
        }

        public void Dispose()
        {
            ygopro.Dispose();
        }
        public void Response(byte[] resp)
        {
            //UnityEngine.Debug.Log(Program.instance.ocgcore.currentMessage + ": " + BitConverter.ToString(resp));
            ygopro.Response(resp);
        }

        public void StartPuzzle(string path)
        {
            if (!ygopro.StartPuzzle(path))
            {
                MessageManager.Cast(InterString.Get("启动残局<#FF0000>[?]</color>失败。", path));
                return;
            }
            else
            {
                Config.SetBool(path[..^4] + "_Enter", true);
                Config.Save();

                Program.instance.ocgcore.condition = OcgCore.Condition.Duel;
                Program.instance.ocgcore.isFirst = true;
                Program.instance.ocgcore.returnServant = Program.instance.editDeck.toHandTest ? Program.instance.editDeck : Program.instance.puzzle;
                Program.instance.ocgcore.timeLimit = 0;
                Program.instance.ocgcore.inAi = true;
                Program.instance.ShiftToServant(Program.instance.ocgcore);
                Program.instance.ocgcore.handler = Response;
            }
        }

        public void StartAI()
        {
            //Program.instance.ocgcore.handler = Response;
        }
        public void StartDuel()
        {

        }

    }
}
