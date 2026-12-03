using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BelfryA11y
{
    /// <summary>
    /// 《钟塔》读屏无障碍补丁。
    ///
    /// 挂载方式与《透明的她与真实的我》一致：BepInEx 5 运行时注入，
    /// **不修改任何游戏文件**，安装就是往游戏根目录拷文件，卸载就是删掉。
    ///
    /// === 第 0 条纪律：像游戏本身就有无障碍，不像外挂 ===
    ///
    /// 本作判定为 **A 路线：复用游戏自己的完全键盘 / 控制器操作**。
    /// 证据与逐界面清点见 `docs/交互形态判定.md`。
    ///
    /// 因此本补丁：
    ///   · 不设「导航模式」，没有 Tab 开关；
    ///   · 不扫屏建控件列表，不维护第二份焦点；
    ///   · 不接管方向键 / 回车 / 空格 / Esc；
    ///   · 不拦游戏自己的 submit / 推进剧情；
    ///   · 只把游戏自己的焦点变化、剧情文本、选项念出来。
    ///
    /// 界面键盘操作本来就在游戏里：`EventSystem` + `StandaloneInputModule`，
    /// 面板由 `UIAutoFocusOnEnable` 自动聚焦，`GlobalFocusFixer` 维护焦点，
    /// `SaveSlotUI` 用自己的 `ISubmitHandler` 完成存读档。
    ///
    /// === 补丁点一览（方法名全部来自 Assembly-CSharp.dll 的反编译实查 / 探针）===
    ///
    ///   功能                        挂载点
    ///   ------------------------    ------------------------------------------
    ///   抓住当前这一行（含配音判定） DialogueCommandExecutor.ExecuteDialogue
    ///   朗读无配音台词              UISceneController.StartTyping
    ///   朗读手书（第 5 章 44 行）   ShoushuDialoguePresenter.PresentLineAsync
    ///   朗读选项 + 数字键选择        ChoiceHandler.ExecuteSelectionLogic / ExecuteRealTimeLogic
    ///   限时选择延长倒计时           ChoiceHandler.AutoDestroyAfterTime（只改 ref delay）
    ///   朗读手机消息                PhoneDialogueManager.AddMessage
    ///   手机选项                    PhoneDialogueManager.HandleChoiceMessages
    ///   手机表情贴纸                PhoneDialogueManager.HandleExpressionMessage
    ///   界面焦点朗读                EventSystem.SetSelectedGameObject
    ///   存读档槽刷新                SaveSlotUI.Refresh
    ///   标题旋转菜单朗读            ClockwiseMenuController.RotateMenuBySteps 等
    ///   真实语音开播（补配音判定）  DialogueCommandExecutor.PlayVoiceDirectly / AudioPlaybackManager.PlayVoice
    /// </summary>
    [BepInPlugin(Guid, "The Belfry A11y Reader", "0.1.0.4")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "belfry.a11y.reader";
        public const string Version = "0.1.0.4";

        internal static ManualLogSource Log;

        // ---- 朗读 ----
        internal static ConfigEntry<bool> CfgReadUnvoiced;
        internal static ConfigEntry<bool> CfgSpeakWhenUnknown;
        internal static ConfigEntry<bool> CfgSpeakName;
        internal static ConfigEntry<bool> CfgReadChoices;
        internal static ConfigEntry<bool> CfgChoiceHotkeys;
        internal static ConfigEntry<float> CfgRealTimeSeconds;
        internal static ConfigEntry<string> CfgSilenceKey;
        internal static ConfigEntry<string> CfgRepeatKey;

        /// <summary>运行中切换语音后端的按键（支持 Alt+Shift+F9 这类写法）。</summary>
        internal static ConfigEntry<string> CfgBackendKey;
        internal static ConfigEntry<string> CfgSpeechBackend;
        internal static ConfigEntry<bool> CfgReadPhone;
        internal static ConfigEntry<bool> CfgReadPhoneSticker;

        // ---- 界面（A 路线：只朗读游戏自己的焦点）----
        internal static ConfigEntry<bool> CfgReadMenus;

        // ---- 其它 ----
        internal static ConfigEntry<bool> CfgStartupHint;
        internal static ConfigEntry<bool> CfgAnnounceOnSkipStop;
        internal static ConfigEntry<bool> CfgDiagLog;

        private Harmony _harmony;
        private float _hintAt = -1f;
        private bool _hinted;

        // 快进状态跟踪：用来检测「按住 Ctrl 快进 → 松手」这个下降沿
        private ScriptEngine _engine;
        private bool _wasFastForward;

        // 场景切换：重读缓冲区与焦点去重都随场景失效
        private int _lastSceneHandle = int.MinValue;

        private void Awake()
        {
            Log = Logger;

            // ============ 朗读 ============
            CfgReadUnvoiced = Config.Bind("朗读", "朗读无配音剧情", true,
                "朗读没有配音的剧情文本（旁白、主角内心、无配音配角）。\n" +
                "有配音的台词不朗读（包括角色名），只放语音——避免读屏和语音叠在一起。\n" +
                "全作 3812 行里 1491 行有配音（39.1%），其余 2321 行靠这个开关才听得到。\n" +
                "无论开关如何，剧情文本都会进入重读缓冲区，退格键随时可以重听。");

            CfgSpeakWhenUnknown = Config.Bind("朗读", "无法判定时也朗读", true,
                "当既抓不到当前行的剧本数据、也没有检测到真实语音时，选择朗读而不是跳过。\n" +
                "检测到语音开播时，即使抓不到剧本数据也不会朗读，避免叠音。");

            CfgSpeakName = Config.Bind("朗读", "朗读时带上说话人", true,
                "在无配音台词前加上说话人名字，例如「许堇：冬，快要到站了，醒醒」。\n" +
                "旁白没有名字，不会加前缀。\n" +
                "有配音的台词永远不加前缀、不朗读——整行让位给游戏语音。");

            CfgReadChoices = Config.Bind("朗读", "朗读选项", true,
                "出现选项时，把全部选项一次念完并编号。\n" +
                "本作剧情选项只有 3 处（表4 两处、表5 一处），另有手机里的选项。\n" +
                "关掉只是不自动念；选项仍会进入重读缓冲区，按退格可以重听。");

            CfgChoiceHotkeys = Config.Bind("朗读", "数字键选择选项", true,
                "用数字键 1-9 选择对应编号的选项（剧情选项与手机选项通用）。\n" +
                "选项按钮是散在画面上的图标，读屏无法用键盘定位，所以需要这个。\n" +
                "这是朗读侧的补全，不改变游戏自己的界面操作路径。");

            CfgRealTimeSeconds = Config.Bind("朗读", "限时选择时长", 20f,
                "限时选择的倒计时秒数，游戏原版硬编码 8 秒。\n" +
                "读屏念完选项需要更多时间，所以默认放宽到 20 秒；填 8 即恢复原版节奏。\n" +
                "**倒计时只能拉长，不能取消**：到点会走这一批最后一条的 ToNumber，\n" +
                "也就是「什么都不做」的沉默分支，取消掉等于删掉一个剧情分支。");

            CfgSilenceKey = Config.Bind("朗读", "沉默按键", "0",
                "在限时选择里立刻选择「沉默」（什么都不做），不必等倒计时走完。\n" +
                "填一个数字（0-9）时主键盘和小键盘都认；也可以填 KeyCode 名称，例如 Z、F1。\n" +
                "留空则关闭。选项用 1-9，所以 0 不会冲突。");

            CfgBackendKey = Config.Bind("朗读", "切换语音后端按键", "Alt+Shift+F9",
                "运行中切换语音后端的按键。可写修饰键组合，例如 F9、Alt+Shift+F9、Ctrl+Alt+F9。\n" +
                "按一下切到下一个「当前可用」的后端（自动 → Tolk → NVDA → 争渡 → SAPI → 自动），\n" +
                "当前不可用的会被跳过并在播报里说明；选择会写进配置文件，下次启动仍生效。\n" +
                "留空则关闭这个功能键。");

            CfgRepeatKey = Config.Bind("朗读", "重读按键", "Backspace",
                "重新朗读当前这一句的按键。填 KeyCode 名称，例如 Backspace、Tab、F1、Home。\n" +
                "留空则关闭这个功能。\n" +
                "只重读剧情文本与选项；菜单焦点、状态提示不会进入重读缓冲区。\n" +
                "警告：游戏原生占用了 A 自动、F 快进、S 快速存档、D 快退、Q 下一选项、\n" +
                "W 流程图、P 返回、N 下一场景、B 返回选项、V 收藏语音、R 历史、L 读档、\n" +
                "F1-F10 各功能、Ctrl 跳过 —— 不要填这些。");

            CfgSpeechBackend = Config.Bind("朗读", "语音后端", "自动",
                "用哪个后端朗读。默认「自动」按 Tolk → NVDA → 争渡 → SAPI 的顺序挑第一个可用的。\n" +
                "可以填：自动 / Tolk / NVDA / 争渡 / SAPI。\n" +
                "钉死某一个主要用来排查问题（例如填 SAPI 就能确认系统语音这条路通不通）；\n" +
                "钉死的后端不可用时**不会**回退到别的后端，而是彻底不出声。");

            CfgReadPhone = Config.Bind("朗读", "朗读手机消息", true,
                "朗读游戏里的手机聊天消息。游戏里共 3 段电话/聊天剧情。");

            CfgReadPhoneSticker = Config.Bind("朗读", "朗读手机表情", true,
                "手机聊天里的表情图片提示为「表情图片」。表情提示不是剧情文本，不进入重读缓冲区。");

            // ============ 界面（A 路线）============
            CfgReadMenus = Config.Bind("界面", "朗读界面焦点", true,
                "朗读游戏自己的界面焦点变化：标题菜单、存读档、设置、画廊、确认框。\n" +
                "本作本来就有完整的键盘 / 控制器操作，补丁不接管按键，也不新增导航模式；\n" +
                "玩家用游戏自己的方向键、回车、Esc 操作，补丁只负责念出当前焦点。\n" +
                "关掉后界面将没有任何朗读（剧情朗读不受影响）。");

            // ============ 其它 ============
            CfgStartupHint = Config.Bind("其它", "启动时播报", true,
                "游戏启动后朗读一句「无障碍补丁已加载」的提示，用来确认读屏通路是通的。\n" +
                "如果你已经能听到剧情朗读，可以关掉它。");

            CfgAnnounceOnSkipStop = Config.Bind("朗读", "快进停止时补念当前句", true,
                "快进（按住 Ctrl，或者按 F）停下来的时候，把停在的那一句补念出来。\n" +
                "快进期间补丁不朗读（否则会刷屏），所以停下来那一刻屏幕上是什么\n" +
                "读屏用户完全不知道 —— 这一项就是补这个缺口。\n" +
                "有配音的行不补念（整行让位给游戏语音，文字仍在重读缓冲区）；\n" +
                "停在选项上时也不会重复念。");

            CfgDiagLog = Config.Bind("其它", "诊断日志", false,
                "把界面焦点路径、存档槽标签、配音判定等排查信息写进 LogOutput.log。\n" +
                "排查完请关掉，否则日志会变得很大。\n" +
                "注意：日志可能含台词原文，**不要公开**（IP 红线，见 README）。");

            try
            {
                Speech.Init(Log);
                if (Speech.Current == Speech.Backend.None)
                    Log.LogWarning("语音不可用: " + Speech.LastError);
                else
                    Log.LogInfo("语音后端就绪: " + Speech.BackendName);
            }
            catch (Exception e)
            {
                Log.LogWarning("语音初始化异常: " + e.Message);
            }

            _harmony = new Harmony(Guid);
            try
            {
                _harmony.PatchAll(typeof(Patches));
                Log.LogInfo("Harmony 补丁已应用。");
            }
            catch (Exception e)
            {
                // PatchAll 抛异常时其他补丁仍然生效，症状极隐蔽，必须 LogError。
                Log.LogError("Harmony 补丁失败: " + e);
            }

            // 真实语音开播的补丁单独挂：不同版本的方法签名可能不同，
            // 逐个 MethodInfo 尝试，任何一个失败都不拖垮主补丁集。
            TryPatchVoiceHooks();

            _hintAt = Time.realtimeSinceStartup + 6f;
            Log.LogInfo("[a11y] loaded v" + Version + " (Mono, BepInEx 5)");
        }

        /// <summary>
        /// 给「真实语音开播」挂前缀。只补 Reader 的配音判定，不改游戏行为。
        ///
        /// 方法名来自 probe_full_dump.log：
        ///   DialogueCommandExecutor.PlayVoiceDirectly
        ///   AudioPlaybackManager.PlayVoice
        /// </summary>
        private void TryPatchVoiceHooks()
        {
            MethodInfo prefix = typeof(Patches).GetMethod(
                "VoicePlayback_Pre", BindingFlags.Static | BindingFlags.NonPublic);
            if (prefix == null) return;

            PatchVoiceMethods(typeof(DialogueCommandExecutor), "PlayVoiceDirectly", prefix);
            PatchVoiceMethods(typeof(AudioPlaybackManager), "PlayVoice", prefix);
        }

        private void PatchVoiceMethods(Type type, string name, MethodInfo prefix)
        {
            try
            {
                MethodInfo[] methods = type.GetMethods(
                    BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                int patched = 0;
                for (int i = 0; i < methods.Length; i++)
                {
                    if (methods[i].Name != name) continue;
                    try
                    {
                        _harmony.Patch(methods[i], prefix: new HarmonyMethod(prefix));
                        patched++;
                    }
                    catch (Exception e)
                    {
                        Log.LogWarning("[a11y] 语音钩子 " + type.Name + "." + name + " 失败: " + e.Message);
                    }
                }
                if (patched > 0)
                    Log.LogInfo("[a11y] 语音钩子已挂: " + type.Name + "." + name + " x" + patched);
            }
            catch (Exception e)
            {
                Log.LogWarning("[a11y] 枚举语音钩子失败: " + type.Name + "." + name + " — " + e.Message);
            }
        }

        private void Update()
        {
            try
            {
                TrackSceneChange();

                MenuFocus.Tick();
                UiNarrator.Tick();
                Choices.Update();

                HandleRepeatKey();
                HandleBackendKey();
                WatchFastForward();
                HandleStartupHint();
            }
            catch (Exception e)
            {
                // 每帧的异常不能刷屏：只记一次
                if (!_updateErrorLogged)
                {
                    _updateErrorLogged = true;
                    Log.LogError("[Plugin] Update 异常: " + e);
                }
            }
        }

        private bool _updateErrorLogged;

        private void TrackSceneChange()
        {
            try
            {
                int handle = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
                if (handle == _lastSceneHandle) return;
                _lastSceneHandle = handle;
                Reader.Reset();
                UiNarrator.Reset();
                KeyEdge.Reset();
                _engine = null;
                _wasFastForward = false;
            }
            catch { }
        }

        private KeyCode _repeatKey = KeyCode.None;
        private bool _repeatKeyParsed;

        private void HandleRepeatKey()
        {
            if (!_repeatKeyParsed)
            {
                _repeatKeyParsed = true;
                _repeatKey = KeyEdge.Parse(CfgRepeatKey != null ? CfgRepeatKey.Value : "");
                if (_repeatKey != KeyCode.None)
                    Log.LogInfo("重读按键: " + _repeatKey);
            }
            if (_repeatKey == KeyCode.None) return;

            if (UiNarrator.IsTextInputFocused()) return;
            if (KeyEdge.Pressed(_repeatKey)) Reader.RepeatCurrent();
        }

        /// <summary>
        /// 运行中切换语音后端。默认 Alt+Shift+F9 —— **本作 F9 是游戏自己的「重放语音」**
        /// （见安装说明.md 的按键表），所以默认避开它；配置项支持 F9 / Alt+Shift+F9 这类写法。
        /// </summary>
        private void HandleBackendKey()
        {
            string spec = CfgBackendKey != null ? CfgBackendKey.Value : "";
            if (!Hotkey.Down(spec)) return;
            if (UiNarrator.IsTextInputFocused()) return;
            Speech.Speak(Speech.CycleAvailable(), true);
        }

        /// <summary>
        /// 盯着 ScriptEngine.isFastForward 的下降沿。
        ///
        /// 快进期间每一行都走 ExecuteDialogue 的 isInstant 分支，直接写
        /// dialogueText、不调用 StartTyping，所以补丁一句都不念（这是对的，
        /// 否则快进会刷屏）。但玩家松手停下来之后，屏幕上停在哪一句他完全不知道。
        ///
        /// 这里在「快进 → 不快进」的那一帧补念一次当前句（有配音的行不补念）。
        /// 缓存的实例在场景切换后会是 Unity 伪空，所以每次为空都重新找。
        /// </summary>
        private void WatchFastForward()
        {
            if (_engine == null)
            {
                _engine = UnityEngine.Object.FindObjectOfType<ScriptEngine>();
                _wasFastForward = _engine != null && _engine.isFastForward;
                return;
            }

            bool now = _engine.isFastForward;
            bool stopped = _wasFastForward && !now;
            _wasFastForward = now;

            if (!stopped) return;
            if (CfgAnnounceOnSkipStop == null || !CfgAnnounceOnSkipStop.Value) return;

            Reader.AnnounceAfterSkipStop();
        }

        private void HandleStartupHint()
        {
            if (_hinted) return;
            if (_hintAt < 0f || Time.realtimeSinceStartup < _hintAt) return;
            _hinted = true;
            if (CfgStartupHint == null || !CfgStartupHint.Value) return;
            if (!Speech.Ready()) return;
            Speech.Speak("钟塔无障碍补丁已加载。标题菜单用上下方向键切换，回车确认；退格键重读当前这一句。", true);
        }

        private void OnDestroy()
        {
            try { Speech.Shutdown(); } catch { }
            try { _harmony?.UnpatchSelf(); } catch { }
            try { Reader.Reset(); } catch { }
            try { UiNarrator.Reset(); } catch { }
        }
    }

    // ==================== 补丁 ====================

    internal static class Patches
    {
        // ---------- 剧情 ----------

        [HarmonyPatch(typeof(DialogueCommandExecutor), nameof(DialogueCommandExecutor.ExecuteDialogue))]
        [HarmonyPrefix]
        private static void ExecuteDialogue_Pre(DialogueScene scene, [HarmonyArgument(2)] bool isInstant)
        {
            // 用 HarmonyArgument(2) 而不是参数名 isInstant：Harmony 默认按**运行时**
            // 的参数名绑定，而运行时名字未必和反编译结果一致 —— 上一版就是在这上面
            // 栽过一次（HandleExpressionMessage 的参数运行时叫 dialogue，不叫
            // phoneDialogue），报错却只出现在 PatchAll 的一行日志里，很隐蔽。
            Reader.NoteScene(scene, isInstant);
        }

        [HarmonyPatch(typeof(UISceneController), nameof(UISceneController.StartTyping))]
        [HarmonyPostfix]
        private static void StartTyping_Post(string text)
        {
            Reader.OnTyping(text);
        }

        [HarmonyPatch(typeof(ShoushuDialoguePresenter), nameof(ShoushuDialoguePresenter.PresentLineAsync))]
        [HarmonyPrefix]
        private static void PresentLine_Pre(string text, bool instant)
        {
            Reader.OnShoushu(text, instant);
        }

        /// <summary>
        /// 真实语音开播。由 Plugin.Awake 里的动态挂载调用，不放进 PatchAll。
        /// 只通知 Reader 做配音判定，不拦、不改、不合成任何游戏行为。
        /// </summary>
        private static void VoicePlayback_Pre()
        {
            Reader.OnVoicePlaybackStarting();
        }

        // ---------- 选项 ----------

        [HarmonyPatch(typeof(ChoiceHandler), nameof(ChoiceHandler.ExecuteSelectionLogic))]
        [HarmonyPostfix]
        private static void Selection_Post(ChoiceHandler __instance, System.Collections.Generic.List<DialogueScene> selectionScenes)
        {
            Choices.RegisterSelection(__instance, selectionScenes);
        }

        [HarmonyPatch(typeof(ChoiceHandler), nameof(ChoiceHandler.ExecuteRealTimeLogic))]
        [HarmonyPostfix]
        private static void RealTime_Post(ChoiceHandler __instance, System.Collections.Generic.List<DialogueScene> realtimeScenes)
        {
            Choices.RegisterRealTime(__instance, realtimeScenes);
        }

        /// <summary>
        /// 限时选择的倒计时。
        ///
        /// **绝不能用「Prefix 返回 false 跳过」** —— AutoDestroyAfterTime 是迭代器，
        /// 跳过会让它返回 null，而调用方是 StartCoroutine(...)，直接 NRE。
        /// 只能改 ref 参数。倒计时是一条真剧情分支（到点走沉默），不能取消。
        /// </summary>
        [HarmonyPatch(typeof(ChoiceHandler), "AutoDestroyAfterTime")]
        [HarmonyPrefix]
        private static void AutoDestroy_Pre(ref float delay)
        {
            try
            {
                float want = Plugin.CfgRealTimeSeconds.Value;
                if (want < 1f) want = 1f;
                if (want > 600f) want = 600f;
                if (want > delay) delay = want;
                Plugin.Log?.LogInfo("[Patches] 限时选择倒计时 " + delay + " 秒");
            }
            catch { }
        }

        // ---------- 手机 ----------

        [HarmonyPatch(typeof(PhoneDialogueManager), "AddMessage")]
        [HarmonyPostfix]
        private static void AddMessage_Post(string messageText, bool isLeft)
        {
            Reader.OnPhoneMessage(messageText, isLeft, null);
        }

        // HandleChoiceMessages / HandleExpressionMessage 都是 private，
        // 外部拿不到 nameof，只能写字符串；名字来自反编译实查。
        [HarmonyPatch(typeof(PhoneDialogueManager), "HandleChoiceMessages")]
        [HarmonyPostfix]
        private static void PhoneChoice_Post(PhoneDialogueManager __instance)
        {
            Choices.RegisterPhone(__instance);
        }

        [HarmonyPatch(typeof(PhoneDialogueManager), "HandleExpressionMessage")]
        [HarmonyPostfix]
        private static void PhoneExpression_Post(PhoneDialogue dialogue)
        {
            bool isLeft = dialogue != null && !string.IsNullOrEmpty(dialogue.LeftText);
            Reader.OnPhoneSticker(isLeft);
        }

        // ---------- 界面焦点（A 路线：只朗读，不接管） ----------

        /// <summary>
        /// 游戏自己把焦点设到某个控件。补丁只念，不改变 selected。
        /// 两个重载都挂：有的面板走单参重载，有的走带 BaseEventData 的。
        /// </summary>
        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.SetSelectedGameObject), new Type[] { typeof(GameObject) })]
        [HarmonyPostfix]
        private static void SetSelected_Post([HarmonyArgument(0)] GameObject selected)
        {
            UiNarrator.OnFocusSet(selected);
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.SetSelectedGameObject), new Type[] { typeof(GameObject), typeof(BaseEventData) })]
        [HarmonyPostfix]
        private static void SetSelectedWithData_Post([HarmonyArgument(0)] GameObject selected)
        {
            UiNarrator.OnFocusSet(selected);
        }

        /// <summary>
        /// 存读档面板打开时，游戏自己的方向导航会从页签跳到 PageUp / 返回游戏，
        /// 根本到不了 12 个存档槽。这里只挡**方向导航**，submit 仍然交给游戏；
        /// 面板关闭后立即恢复，不影响任何其它界面。
        /// </summary>
        [HarmonyPatch(typeof(StandaloneInputModule), "SendMoveEventToSelectedObject")]
        [HarmonyPrefix]
        private static bool SendMove_Pre()
        {
            // 存档 / 设置 / 画廊面板由 MenuFocus 接管方向键；
            // 确认框或画廊放大层打开时还给游戏自己。
            return !MenuFocus.Active || MenuFocus.ConfirmOpen || MenuFocus.OverlayOpen;
        }

        /// <summary>
        /// 存档槽刷新（存档完成、切页、读档后重绘）。
        /// 只在该槽仍是当前焦点时重念一次，不改变任何存档行为。
        /// </summary>
        [HarmonyPatch(typeof(SaveSlotUI), "Refresh")]
        [HarmonyPostfix]
        private static void SaveSlotRefresh_Post(SaveSlotUI __instance)
        {
            UiNarrator.RefreshCurrent(__instance != null ? __instance.gameObject : null, "存档信息已更新。");
        }

        /// <summary>
        /// 设置选项切换后立即重念当前项，让「已选中」「窗口 / 全屏」等状态
        /// 不需要玩家再按一次方向键才听到。
        /// </summary>
        [HarmonyPatch(typeof(SettingsSelectionGroup), "OnVisualChanged")]
        [HarmonyPostfix]
        private static void SettingsSelectionChanged_Post(SettingsSelectionGroup __instance)
        {
            if (MenuFocus.SuppressSettingsRefresh) return;
            UiNarrator.RefreshCurrent(__instance != null ? __instance.gameObject : null, "");
        }

        /// <summary>
        /// 设置选项组：在已选中的「是 / 否」上再按一次回车时切到下一项，
        /// 而不是什么都不发生。只对带 SettingsSelectionGroup 的组生效。
        /// </summary>
        [HarmonyPatch(typeof(ButtonSelectionGroup), "OnButtonSelected")]
        [HarmonyPrefix]
        private static bool SettingsSelectionToggle_Pre(
            ButtonSelectionGroup __instance, SelectionButton target)
        {
            return !MenuFocus.TryToggleSettings(__instance, target);
        }

        // ---------- 标题旋转菜单（只朗读当前正中项） ----------

        [HarmonyPatch(typeof(ClockwiseMenuController), "InitializeButtonPositions")]
        [HarmonyPostfix]
        private static void RingInit_Post(ClockwiseMenuController __instance)
        {
            UiNarrator.OnRingRotated(__instance);
        }

        [HarmonyPatch(typeof(ClockwiseMenuController), "RotateMenuBySteps")]
        [HarmonyPostfix]
        private static void RingRotate_Post(ClockwiseMenuController __instance)
        {
            UiNarrator.OnRingRotated(__instance);
        }
    }
}
