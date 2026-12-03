using System;
using System.Reflection;
using TMPro;
using UnityEngine;

namespace BelfryA11y
{
    /// <summary>
    /// 剧情朗读的状态机。
    ///
    /// === 数据从哪来 ===
    ///
    /// 《钟塔》的驱动链是：
    ///   ScriptEngine.DisplayNextLine
    ///     → DialogueCommandExecutor.ExecuteDialogue(scene, index, isInstant)
    ///         → UISceneController.UpdateCharacterUI(scene)      设说话人
    ///         → UISceneController.StartTyping(localizedDialogue) 显示台词
    ///         （手书行走 ShoushuDialoguePresenter.PresentLineAsync，不经过 StartTyping）
    ///
    /// 所以：
    ///   · ExecuteDialogue 的 Prefix 抓住「当前这一行的 DialogueScene」，
    ///     里面同时有 VoiceFilename（判定有没有配音）和 CharacterName。
    ///   · StartTyping / PresentLineAsync 才是真正「这一行开始显示」的时刻。
    ///
    /// === 三条显示路径，一条都不能漏 ===
    ///
    ///   1. 普通显示        → StartTyping(text)             → Consume(...)
    ///   2. 手书显示        → PresentLineAsync(text, false) → Consume(...)
    ///   3. **瞬时显示**    → ExecuteDialogue 的 isInstant 分支直接写
    ///                        dialogueText.text，**不调用 StartTyping**。
    ///                        快进（按住 Ctrl / 按 F）与回退都走这一条。
    ///
    /// === 重读缓冲区 ===
    ///
    /// 退格键念的是 <see cref="Repeat"/>。这一版把「什么能进缓冲区」写死：
    ///
    ///   · **剧情文本**（对话 / 旁白 / 心理 / 手书）—— 包括有配音的行；
    ///   · **选项**（剧情选项、手机选项）；
    ///   · 手机聊天正文按剧情文本处理。
    ///
    /// 其余一律不进：菜单焦点、界面名字、状态提示（「已选择 2」「界面已更新」）、
    /// 表情贴纸提示、语音后端切换提示。它们直接走 Speech。
    ///
    /// === 配音识别（本版重点）===
    ///
    /// 判据不再只看 `VoiceFilename` 是否为空，而是按可信度从高到低：
    ///
    ///   1. `VoiceFilename` 非空且不是 `none/null/0/-1` 之类的占位值 → 有配音；
    ///   2. 补丁在游戏自己的 `PlayVoiceDirectly` 路径上听到真实语音开播
    ///      （`OnVoicePlaybackStarting`）→ 有配音；
    ///   3. `ExecuteDialogue` 的 pending 与屏幕上显示的文字对不上时，
    ///      用 `ScriptEngine.GetCurrentDisplayedScene()` 重新取当前行，
    ///      避免拿上一行的 VoiceFilename 误判当前行；
    ///   4. 仍取不到时，若 1.25 秒内听到过语音 → 按有配音处理，不朗读；
    ///      否则才按「无配音」朗读（受 `无法判定时也朗读` 开关约束）。
    ///
    /// 有配音的行**不朗读任何内容**（包括角色名），只 `Speech.Stop()` 让位给
    /// 游戏语音；正文仍写进缓冲区，玩家主动按退格时可以听文字（不带上角色名）。
    /// </summary>
    internal static class Reader
    {
        private sealed class Line
        {
            public string Speech = "";     // 已加工好的朗读文本（含说话人前缀）
            public string Body = "";       // 只有台词正文（有配音的行只用它进缓冲区）
            public bool HasVoice;          // 这一行有配音 → 不朗读，只放语音
            public string Raw = "";        // 原始台词
            public string Speaker = "";
            public string Type = "";
        }

        private static Line _pending;      // 刚从 ExecuteDialogue 拿到的行，尚未显示
        private static Line _current;      // 正在显示的那一行

        private static ScriptEngine _engine;

        // 极短时间内同一句重复触发时的去重哨兵。**不是**重读缓冲区。
        private static string _lastSpoken = "";
        private static float _lastSpeakAt = float.NegativeInfinity;
        private static float _currentSpokenAt = float.NegativeInfinity;

        // 真实语音开播时刻。用于补 VoiceFilename 漏判/空值的情况。
        private static float _voiceHeardAt = float.NegativeInfinity;
        private const float VoiceRecentlySeconds = 1.25f;

        public static bool HasJudged { get; private set; }

        // ================= 唯一出口 =================

        /// <summary>朗读一段剧情文本：去重 → 进重读缓冲区 → 出声。</summary>
        private static void SpeakLine(string text, bool interrupt)
        {
            if (string.IsNullOrEmpty(text)) return;
            text = text.Trim();
            if (text.Length == 0) return;

            if (text == _lastSpoken && Time.realtimeSinceStartup - _lastSpeakAt < 0.4f) return;

            _lastSpoken = text;
            _lastSpeakAt = Time.realtimeSinceStartup;
            _currentSpokenAt = _lastSpeakAt;
            Repeat.Say(text, interrupt);
        }

        // ================= 供 Patch 调用 =================

        /// <summary>
        /// ExecuteDialogue 的 Prefix：记住这一行。
        ///
        /// isInstant 为 true 表示这一行是「直接写 dialogueText」显示的
        /// （快进 / 回退 / 非停顿指令），不会走 StartTyping，所以这里就得
        /// 把缓冲区更新掉，否则松开快进后按退格会念到快进之前的句子。
        /// </summary>
        public static void NoteScene(DialogueScene scene, bool isInstant)
        {
            if (scene == null) return;
            try
            {
                string type = scene.TypeName ?? "";

                // 不是会显示在台词框里的类型（转场 / 选择 / 成就 / 动画……）
                // 既不该占 pending，也不该进重读缓冲区。
                // 尤其是「成就」：它的 Dialogue 字段装的是成就 ID（例如 ACV_1），
                // 记进去会让退格念出一串代号。
                if (!IsStoryType(type))
                {
                    _pending = null;
                    return;
                }

                Line line = BuildLine(scene);
                if (line == null) return;

                DiagSettingsOnce();
                LogDiag("[Reader] NoteScene 类型=" + type
                        + " instant=" + isInstant
                        + " ff=" + EngineFastForward()
                        + " rb=" + EngineRollingBack()
                        + " 有配音=" + line.HasVoice);

                if (isInstant)
                {
                    _pending = null;

                    // 瞬时显示不只有快进：读档跳转、回退、场景边界也走这条路。
                    // 快进/回退期间只记不念（否则刷屏）；其余瞬时显示（新游戏第一帧、
                    // 读档跳转）必须按普通台词处理，否则第一句会永远静音。
                    bool silent = EngineFastForward() || EngineRollingBack();
                    if (silent)
                    {
                        _current = line;
                        HasJudged = true;
                        // 有配音的行只把正文放进缓冲区：不自动朗读，也不把角色名塞进去。
                        string note = line.HasVoice && !string.IsNullOrEmpty(line.Body)
                            ? line.Body
                            : line.Speech;
                        Repeat.Note(note);
                        return;
                    }

                    Choices.ClearStory();
                    Choices.ClearPhone();
                    JudgeLine(line);
                    return;
                }

                _pending = line;
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("[Reader] NoteScene 失败: " + e.Message);
            }
        }

        /// <summary>UISceneController.StartTyping 的 Postfix。</summary>
        public static void OnTyping(string text)
        {
            Consume(text);
        }

        /// <summary>ShoushuDialoguePresenter.PresentLineAsync 的 Prefix。</summary>
        public static void OnShoushu(string text, bool instant)
        {
            // instant=true 是回退/快进路径，不朗读；缓冲区已由 NoteScene 处理
            if (instant) return;
            Consume(text);
        }

        /// <summary>
        /// 游戏自己的语音播放路径（`PlayVoiceDirectly`）开播时调用。
        ///
        /// 目的不是「用音频事件替代剧本字段」，而是补上字段漏判：
        /// 若这一行实际有语音，就不能让 TTS 叠在上面。
        /// </summary>
        public static void OnVoicePlaybackStarting()
        {
            _voiceHeardAt = Time.realtimeSinceStartup;

            // 优先标记「还没显示的那一行」；此时不要动正在显示的上一行。
            if (_pending != null)
            {
                _pending.HasVoice = true;
                return;
            }

            if (_current != null && !_current.HasVoice)
            {
                _current.HasVoice = true;

                // 若这一行已经被误朗读，把带角色名的旧缓冲区条目换成纯正文。
                if (!string.IsNullOrEmpty(_current.Body))
                {
                    Repeat.Forget(_current.Speech);
                    Repeat.Note(_current.Body);
                }

                // 语音开播就立刻让位。
                if (Time.realtimeSinceStartup - _currentSpokenAt < 1.5f)
                {
                    try { Speech.Stop(); } catch { }
                    _lastSpoken = "";
                }
            }
        }

        /// <summary>与 ScriptEngine.IsStopPoint 同一套判定：真正停在屏幕上等玩家的类型。</summary>
        private static bool IsStoryType(string t)
        {
            return t == "对话" || t == "旁白" || t == "心理" || t == "手书";
        }

        private static ScriptEngine Engine()
        {
            if (_engine == null)
                _engine = UnityEngine.Object.FindObjectOfType<ScriptEngine>();
            return _engine;
        }

        private static bool EngineFastForward()
        {
            try { ScriptEngine e = Engine(); return e != null && e.isFastForward; }
            catch { return false; }
        }

        private static bool EngineRollingBack()
        {
            try { ScriptEngine e = Engine(); return e != null && e.IsRollingBack; }
            catch { return false; }
        }

        private static bool _settingsDiagOnce;

        private static void DiagSettingsOnce()
        {
            if (_settingsDiagOnce) return;
            _settingsDiagOnce = true;
            try
            {
                var pd = PersistentDataManager.Instance;
                if (pd != null && pd.persistentData != null)
                {
                    LogDiag("[Reader] 持久设置 isAutoFast=" + pd.persistentData.isAutoFast
                            + " fastForwardAll=" + pd.persistentData.fastForwardAll
                            + " readDialogues=" + (pd.persistentData.readDialogues != null
                                ? pd.persistentData.readDialogues.Count : -1));
                }
                LogDiag("[Reader] ScriptEngine isFastForward=" + EngineFastForward()
                        + " IsRollingBack=" + EngineRollingBack());
            }
            catch (Exception e) { LogDiag("[Reader] 设置诊断失败: " + e.Message); }
        }

        /// <summary>
        /// `VoiceFilename` 是否表示「这一行真的有配音」。
        ///
        /// 剧本里目前只有空串与非空资源名两种写法，但玩家/后续版本可能写入
        /// `none` / `null` / `0` / `-1` 这类占位值。把它们当成有配音会让整行
        /// 静默（TTS 让位，游戏却放不出声音），所以这里显式排除。
        /// </summary>
        private static bool HasVoiceFilename(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return false;
            string v = raw.Trim();
            if (v.Length == 0) return false;

            string lower = v.ToLowerInvariant();
            if (lower == "none" || lower == "null" || lower == "nil"
                || lower == "0" || lower == "-1" || lower == "no")
                return false;

            return true;
        }

        private static Line BuildLine(DialogueScene scene)
        {
            if (scene == null) return null;
            var line = new Line
            {
                Type = scene.TypeName ?? "",
                Speaker = TextProc.CleanName(scene.CharacterName),
                Raw = scene.Dialogue ?? "",
                HasVoice = HasVoiceFilename(scene.VoiceFilename)
            };
            line.Body = TextProc.ToSpeech(line.Raw);
            line.Speech = BuildSpeech(line.Speaker, line.Raw);
            return line;
        }

        /// <summary>真正决定「这一句念不念」。</summary>
        private static void Consume(string shownText)
        {
            try
            {
                // 一句新台词开始显示，说明屏幕上的选项按钮一定已经没了。
                // 选项列表必须在这里作废，不能只靠「玩家按了数字键就清」——
                // 鼠标点选项根本不经过我们的按键处理，列表会一直留着，
                // 之后每次退格都会去念那几个早就没了的选项。
                Choices.ClearStory();
                Choices.ClearPhone();

                Line line = TakePending(shownText);
                if (line == null) line = ResolveCurrentLine();

                if (line == null)
                {
                    // 没抓到 scene（例如从存档跳进来、或场景切换的边界）。
                    // 先看有没有真实语音开播；有就按有配音处理，绝不朗读。
                    string fallback = TextProc.ToSpeech(shownText);
                    if (TextProc.IsTrivial(fallback)) return;

                    if (!Plugin.CfgSpeakWhenUnknown.Value)
                    {
                        // 不自动念，但屏幕上确实显示了剧情文本：仍然允许退格重听。
                        Repeat.Note(fallback);
                        return;
                    }

                    HasJudged = true;
                    _current = new Line
                    {
                        Speech = fallback,
                        Raw = shownText,
                        HasVoice = VoicePlayedRecently()
                    };

                    if (_current.HasVoice)
                    {
                        Speech.Stop();
                        Repeat.Note(fallback);
                        _lastSpoken = "";
                        return;
                    }

                    SpeakLine(fallback, true);
                    return;
                }

                _current = line;
                HasJudged = true;
                LogDiag("[Reader] 判定 有配音=" + line.HasVoice
                        + " 类型=" + line.Type
                        + " 说话人=" + line.Speaker
                        + " 正文=" + line.Body);

                JudgeLine(line);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("[Reader] Consume 失败: " + e.Message);
            }
        }

        /// <summary>
        /// 对一行已经确定的剧情文本做朗读判定。
        /// 普通显示、瞬时显示（非快进）都走这里，保证两条路只有一套规则。
        /// </summary>
        private static void JudgeLine(Line line)
        {
            if (line == null) return;
            _current = line;
            HasJudged = true;

            if (line.HasVoice)
            {
                // 有配音：放语音，不朗读（包括角色名），并打断上一句未读完的朗读。
                // 缓冲区只收正文，不收角色名 —— 玩家按退格重听时也不会念出名字。
                Speech.Stop();
                Repeat.Note(!string.IsNullOrEmpty(line.Body) ? line.Body : line.Speech);
                _lastSpoken = "";
                _currentSpokenAt = float.NegativeInfinity;
                return;
            }

            // 无配音：进缓冲区是必须的；是否自动念由开关决定。
            if (!Plugin.CfgReadUnvoiced.Value)
            {
                Repeat.Note(line.Speech);
                return;
            }

            if (string.IsNullOrEmpty(line.Speech) || TextProc.IsTrivial(line.Speech))
            {
                Repeat.Note(line.Speech);
                return;
            }

            SpeakLine(line.Speech, true);
        }

        /// <summary>
        /// 取出 pending，并核对它和屏幕上真正显示的文字是不是同一行。
        ///
        /// 为什么要核对：读档 / 跳转 / 场景切换时，pending 可能停在上一条
        /// 指令上；若直接拿它的 VoiceFilename 判断，会把有配音的行当无配音读，
        /// 或者把无配音的行静默掉。对不上就丢弃，交给 ResolveCurrentLine 重取。
        /// </summary>
        private static Line TakePending(string shownText)
        {
            Line p = _pending;
            _pending = null;
            if (p == null) return null;

            string raw = TextProc.Fingerprint(p.Raw);
            string shown = TextProc.Fingerprint(shownText);
            if (raw.Length == 0 || shown.Length == 0) return p;

            if (raw.IndexOf(shown, StringComparison.Ordinal) >= 0
                || shown.IndexOf(raw, StringComparison.Ordinal) >= 0)
                return p;

            LogDiag("[Reader] pending 与显示文字不一致，改从 ScriptEngine 重取当前行。");
            return null;
        }

        /// <summary>
        /// 从游戏自己的「当前显示行」取 scene（不猜、不扫屏）。
        /// 方法名来自 probe_full_dump.log 的运行时方法清单。
        /// 用反射调用，避免游戏更新改签名时整个插件编译不过。
        /// </summary>
        private static Line ResolveCurrentLine()
        {
            try
            {
                ScriptEngine engine = UnityEngine.Object.FindObjectOfType<ScriptEngine>();
                if (engine == null) return null;

                object scene = InvokeNoArg(engine, "GetCurrentDisplayedScene")
                               ?? InvokeNoArg(engine, "GetCurrentScene");
                DialogueScene ds = scene as DialogueScene;
                if (ds == null) return null;

                Line line = BuildLine(ds);
                if (line == null || !IsStoryType(line.Type)) return null;
                return line;
            }
            catch (Exception e)
            {
                LogDiag("[Reader] 重取当前行失败: " + e.Message);
                return null;
            }
        }

        private static object InvokeNoArg(object target, string method)
        {
            try
            {
                MethodInfo mi = target.GetType().GetMethod(
                    method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, Type.EmptyTypes, null);
                return mi != null ? mi.Invoke(target, null) : null;
            }
            catch { return null; }
        }

        private static bool VoicePlayedRecently()
        {
            return !float.IsNegativeInfinity(_voiceHeardAt)
                && Time.realtimeSinceStartup - _voiceHeardAt <= VoiceRecentlySeconds;
        }

        private static void LogDiag(string msg)
        {
            try
            {
                if (Plugin.CfgDiagLog != null && Plugin.CfgDiagLog.Value && Plugin.Log != null)
                    Plugin.Log.LogInfo(msg);
            }
            catch { }
        }

        /// <summary>说话人名 + 台词，拼成要念的一整句。</summary>
        private static string BuildSpeech(string speaker, string raw)
        {
            string body = TextProc.ToSpeech(raw);
            if (string.IsNullOrEmpty(body)) return "";

            if (!Plugin.CfgSpeakName.Value || string.IsNullOrEmpty(speaker)) return body;
            return speaker + "：" + body;
        }

        /// <summary>直接从屏幕上的 TMP 读当前台词（兜底用）。</summary>
        private static string LiveSpeech()
        {
            try
            {
                var ui = UnityEngine.Object.FindObjectOfType<UISceneController>();
                if (ui == null || ui.dialogueText == null) return "";

                string body = TextProc.ToSpeech(ui.dialogueText.text);
                if (string.IsNullOrEmpty(body)) return "";

                string name = ui.characterNameText != null
                    ? TextProc.CleanName(ui.characterNameText.text) : "";
                if (Plugin.CfgSpeakName.Value && !string.IsNullOrEmpty(name))
                    return name + "：" + body;
                return body;
            }
            catch { return ""; }
        }

        // ================= 重读 =================

        /// <summary>重读当前这一句。Backspace。</summary>
        public static void RepeatCurrent()
        {
            try
            {
                if (UiNarrator.IsTextInputFocused()) return;

                // 停在选项上时优先重念选项 —— 这时屏幕上没有「一句台词」可读，
                // 玩家按退格想听的就是那几个选项。
                if (Choices.RepeatAnnounce()) return;

                if (Repeat.HasContent)
                {
                    // 直接用 Speech，不走 SpeakLine：它的 0.4 秒同句去重
                    // 会把「刚念完马上按退格再听一遍」这个正当操作吃掉。
                    Repeat.Again();
                    return;
                }

                // 缓冲区还是空的（刚进游戏就按了退格）：念屏幕上现成的那一句
                string live = LiveSpeech();
                if (!string.IsNullOrEmpty(live))
                {
                    Speech.Speak(live, true);
                    return;
                }

                Speech.Speak("没有可以重读的内容。", true);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("[Reader] Repeat 失败: " + e.Message);
            }
        }

        // ================= 快进停下来 =================

        /// <summary>
        /// 快进（按住 Ctrl / 按 F）停止时调用：把停在的那一句补念出来，
        /// 否则玩家松开 Ctrl 之后屏幕上是什么完全不知道。
        ///
        /// **有配音的行不补念**：整行的朗读通路应该只有游戏语音；
        /// 补丁只把文字留在缓冲区里，玩家要听文字时自己按退格。
        /// 停在选项上时不念 —— 选项出现的那一刻已经完整播报过一遍了。
        /// </summary>
        public static void AnnounceAfterSkipStop()
        {
            try
            {
                if (Choices.HasChoices) return;

                Line line = _current;
                if (line != null && line.HasVoice)
                {
                    Speech.Stop();
                    return;
                }

                string text = line != null && !string.IsNullOrEmpty(line.Speech)
                    ? line.Speech
                    : (Repeat.HasContent ? Repeat.Current : LiveSpeech());
                if (string.IsNullOrEmpty(text)) return;

                // 没抓到行时仍要防止「语音其实在放」的误判。
                if (line == null && VoicePlayedRecently())
                {
                    Speech.Stop();
                    return;
                }

                // 走 SpeakLine：如果停下来的正好是刚刚念过的那一句，去重会拦住它，
                // 不会出现「停下来又念一遍一样的」。
                SpeakLine(text, true);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("[Reader] AnnounceAfterSkipStop 失败: " + e.Message);
            }
        }

        /// <summary>快进期间是否应该继续更新缓冲区（永远要，见 NoteScene 的注释）。</summary>
        public static string BufferForDiag { get { return Repeat.Current; } }

        // ================= 手机 =================

        public static void OnPhoneMessage(string text, bool isLeft, string speaker)
        {
            if (!Plugin.CfgReadPhone.Value) return;
            try
            {
                // 手机聊天的后续消息不走 StartTyping，所以剧情选项那一侧的清理
                // 不会顺手发生，这里要自己把手机选项作废。
                Choices.ClearPhone();

                string body = TextProc.ToSpeech(text);
                if (string.IsNullOrEmpty(body)) return;
                string prefix = string.IsNullOrEmpty(speaker)
                    ? (isLeft ? "对方：" : "我：")
                    : speaker + "：";
                SpeakLine(prefix + body, true);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning("[Reader] OnPhoneMessage 失败: " + e.Message);
            }
        }

        public static void OnPhoneSticker(bool isLeft)
        {
            if (!Plugin.CfgReadPhone.Value || !Plugin.CfgReadPhoneSticker.Value) return;
            // 表情提示不是剧情文本，不进重读缓冲区。
            Speech.Speak(isLeft ? "对方发来一张表情图片。" : "我发了一张表情图片。", true);
        }

        /// <summary>场景切换时清掉残留状态（重读缓冲区同步失效）。</summary>
        public static void Reset()
        {
            _pending = null;
            _current = null;
            _engine = null;
            _lastSpoken = "";
            _lastSpeakAt = float.NegativeInfinity;
            _currentSpokenAt = float.NegativeInfinity;
            _voiceHeardAt = float.NegativeInfinity;
            HasJudged = false;
            Repeat.Clear();
        }
    }
}
