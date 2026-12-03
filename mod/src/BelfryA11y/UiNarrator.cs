using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BelfryA11y
{
    /// <summary>
    /// 界面焦点朗读 —— 第 0 条纪律的 A 路线实现。
    ///
    /// === 本作判定为 A：游戏本来就有完整的键盘 / 控制器操作 ===
    ///
    /// 证据：
    ///   · Steam 商店页标注「完全支持控制器」；
    ///   · 运行时存在 `StandaloneInputModule` + `EventSystem`；
    ///   · `GlobalFocusFixer` 每 0.2 秒维护游戏自己的选中态；
    ///   · 四个面板挂 `UIAutoFocusOnEnable`，打开即自动聚焦；
    ///   · `SaveSlotUI` 实现 `ISubmitHandler`，存档槽的键盘提交是游戏自己的路径；
    ///   · `MainBarNavigationController` 用 `SetSelectedGameObject` 做横条导航。
    ///
    /// 所以本类**只做一件事：把游戏自己的焦点变化念出来**。
    ///
    ///   · 不扫屏建控件列表；
    ///   · 不维护第二份焦点索引；
    ///   · 不接管方向键 / 回车 / 空格 / Esc；
    ///   · 不拦游戏自己的 submit / 推进剧情；
    ///   · 不新增「导航模式」开关。
    ///
    /// 玩家进入界面后，键盘直接可用 —— 因为那本来就是游戏的键盘操作。
    ///
    /// === 存读档界面的专门处理 ===
    ///
    /// 旧实现用 UiNav 自己维护选中项、再 `Button.onClick.Invoke()` 激活存档槽。
    /// 这绕过了 `SaveSlotUI.OnSubmit`（游戏自己的键盘提交路径），也是
    /// 「存档读档会执行两次 / 焦点被 GlobalFocusFixer 抢回去 / 空槽全念成
    /// 同一句『无存档』」的来源。现在：
    ///
    ///   · 激活由玩家回车交给 uGUI，游戏自己调 `SaveSlotUI.OnSubmit`；
    ///   · 朗读直接读 `SaveSlotUI` 的槽位字段，并用游戏自己的 `IsValidSave()`
    ///     区分空槽与有存档；
    ///   · 存档完成后 `SaveSlotUI.Refresh` 会通知本类刷新当前槽的朗读。
    ///
    /// === 标签来源 ===
    ///
    /// 优先读控件子树 / 同一行的 TMP 或旧版 Text；标题环菜单五个按钮的文字
    /// 画在图片上（场景树里没有任何 TMP），只能按**画面上可见的美术字**
    /// 做中文映射（Start / Load / Gallery / Options / Exit）。原始对象名
    /// 永远只进诊断日志，不当朗读标签。
    /// </summary>
    internal static class UiNarrator
    {
        private static GameObject _lastGo;
        private static string _lastText = "";
        private static float _lastAt = float.NegativeInfinity;

        // ================= 每帧 / 事件入口 =================

        /// <summary>
        /// 读 `EventSystem.currentSelectedGameObject`。这是**游戏自己的焦点**，
        /// 不是补丁另建的列表；每帧只比较引用，不做 FindObjectsOfType 扫描。
        /// </summary>
        public static void Tick()
        {
            try
            {
                EventSystem es = EventSystem.current;
                if (es == null)
                {
                    _lastGo = null;
                    return;
                }

                GameObject go = es.currentSelectedGameObject;
                if (go == null)
                {
                    _lastGo = null;
                    return;
                }

                if (go == _lastGo) return;
                Announce(go, null);
            }
            catch { }
        }

        /// <summary>EventSystem.SetSelectedGameObject 的 Postfix（立即响应，不等下一帧）。</summary>
        public static void OnFocusSet(GameObject go)
        {
            if (go == null) return;
            Announce(go, null);
        }

        /// <summary>场景切换：清掉上一场景的去重状态。</summary>
        public static void Reset()
        {
            _lastGo = null;
            _lastText = "";
            _lastAt = float.NegativeInfinity;
        }

        /// <summary>当前焦点是不是文本输入框（用来给补丁自己的热键让路）。</summary>
        public static bool IsTextInputFocused()
        {
            try
            {
                EventSystem es = EventSystem.current;
                if (es == null) return false;
                GameObject go = es.currentSelectedGameObject;
                if (go == null) return false;
                if (go.GetComponent<TMP_InputField>() != null) return true;
                if (go.GetComponent<InputField>() != null) return true;
                if (go.GetComponentInParent<TMP_InputField>() != null) return true;
                return go.GetComponentInParent<InputField>() != null;
            }
            catch { return false; }
        }

        /// <summary>
        /// 当前焦点是否落在游戏自己的模态界面里。
        /// 只用于**让数字键别误触剧情选项**，不参与朗读，也不改变界面操作。
        /// </summary>
        public static bool MenuOwnsKeyboard()
        {
            try
            {
                EventSystem es = EventSystem.current;
                if (es == null) return false;
                GameObject go = es.currentSelectedGameObject;
                if (go == null) return false;

                Transform t = go.transform;
                for (int up = 0; up < 8 && t != null; up++)
                {
                    string n = t.gameObject.name ?? "";
                    if (n == "SaveAndLoad" || n == "SettingPanel" || n == "Gallery"
                        || n == "ConfirmPanel" || n == "CGPanel" || n == "MoviePanel")
                        return true;
                    t = t.parent;
                }
                return false;
            }
            catch { return false; }
        }

        /// <summary>
        /// 存档槽刷新后，如果**正是它**仍持有焦点，重念一次更新后的内容。
        /// 其它槽刷新时不能拿当前焦点乱念。
        /// </summary>
        public static void RefreshCurrent(GameObject onlyIf, string prefix)
        {
            try
            {
                EventSystem es = EventSystem.current;
                if (es == null || es.currentSelectedGameObject == null) return;

                GameObject go = es.currentSelectedGameObject;
                if (onlyIf != null && go != onlyIf && !go.transform.IsChildOf(onlyIf.transform)) return;

                AnnounceForce(go, prefix);
            }
            catch { }
        }

        // ================= 标题旋转菜单 =================

        /// <summary>
        /// 标题画面是旋转环形菜单：上/下方向键「转动」圆环，回车执行正中间那一项。
        /// 这是游戏自己的键位语义，补丁不接管；补丁只负责在转动后把**当前正中项**
        /// 念出来，让玩家知道回车会执行什么。
        /// </summary>
        public static void OnRingRotated(ClockwiseMenuController controller)
        {
            if (controller == null) return;
            if (Plugin.CfgReadMenus == null || !Plugin.CfgReadMenus.Value) return;
            try
            {
                Button center = FindCenterButton(controller);
                if (center == null) return;
                Announce(center.gameObject, "标题菜单，当前项：");
            }
            catch { }
        }

        /// <summary>
        /// 找圆环当前正中项。
        ///
        /// 优先用几何：五个按钮绕圆环排布，正中项离圆环中心最近。
        /// 若距离分不开（都在圆周上），退回层级顺序的第 3 个 ——
        /// `ClockwiseMenuController.Awake` 的 `_buttonDataList[2]` 就是初始正中项，
        /// 而场景树里 Buttons 下第三个正是 Start。
        ///
        /// 这里只是**朗读**的定位，不改变任何输入或游戏状态；定位不确定时
        /// 只写诊断日志，不拿对象名当标签。
        /// </summary>
        private static Button FindCenterButton(ClockwiseMenuController controller)
        {
            // 反编译实查：ClockwiseMenuController 的 `_buttonDataList[2]`
            // 就是 ExecuteButtonAction 执行的那一项（环形菜单的正中项）。
            // 这是游戏自己的状态，比几何猜测可靠。
            try
            {
                FieldInfo listField = typeof(ClockwiseMenuController).GetField(
                    "_buttonDataList", BindingFlags.Instance | BindingFlags.NonPublic);
                IList data = listField != null ? listField.GetValue(controller) as IList : null;
                if (data != null && data.Count > 2)
                {
                    object dataItem = data[2];
                    if (dataItem != null)
                    {
                        FieldInfo rectField = dataItem.GetType().GetField(
                            "buttonRect", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        RectTransform rt = rectField != null ? rectField.GetValue(dataItem) as RectTransform : null;
                        Button btn = rt != null ? rt.GetComponent<Button>() : null;
                        if (btn != null)
                        {
                            Diag("[Narrator] 标题环正中项按 _buttonDataList[2]: " + btn.gameObject.name);
                            return btn;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Diag("[Narrator] 读 _buttonDataList 失败，退回几何: " + e.Message);
            }

            List<Button> buttons = new List<Button>();
            Button[] all = controller.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].isActiveAndEnabled) buttons.Add(all[i]);
            }
            if (buttons.Count == 0) return null;
            if (buttons.Count <= 2) return buttons[0];

            RectTransform ring = controller.transform as RectTransform;
            Vector3 center = ring != null
                ? ring.TransformPoint(ring.rect.center)
                : controller.transform.position;

            int best = 0, second = 1;
            float bestD = float.MaxValue, secondD = float.MaxValue;
            for (int i = 0; i < buttons.Count; i++)
            {
                float d = Vector3.Distance(buttons[i].transform.position, center);
                if (d < bestD)
                {
                    secondD = bestD;
                    second = best;
                    bestD = d;
                    best = i;
                }
                else if (d < secondD)
                {
                    secondD = d;
                    second = i;
                }
            }

            bool distinct = secondD > bestD * 1.25f + 0.001f;
            if (distinct)
            {
                Diag("[Narrator] 标题环正中项按几何判定: " + buttons[best].gameObject.name
                     + " d=" + bestD.ToString("F1") + " second=" + secondD.ToString("F1"));
                return buttons[best];
            }

            // 距离分不开：按层级顺序取第 3 个（索引 2），与游戏初始正中项一致。
            buttons.Sort((a, b) => a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex()));
            int idx = Mathf.Clamp(2, 0, buttons.Count - 1);
            Diag("[Narrator] 标题环几何不可分，退回层级第 3 项: "
                 + buttons[idx].gameObject.name);
            return buttons[idx];
        }

        // ================= 朗读 =================

        private static void Announce(GameObject go, string prefix)
        {
            if (Plugin.CfgReadMenus == null || !Plugin.CfgReadMenus.Value) return;
            if (go == null || !go.activeInHierarchy) return;

            string body = Describe(go);
            if (string.IsNullOrEmpty(body)) return;
            string text = (prefix ?? "") + body;

            float now = Time.realtimeSinceStartup;
            if (go == _lastGo && text == _lastText && now - _lastAt < 0.35f) return;

            _lastGo = go;
            _lastText = text;
            _lastAt = now;
            Speech.Speak(text, true);
            Diag("[Narrator] " + text + " | " + PathOf(go.transform));
        }

        private static void AnnounceForce(GameObject go, string prefix)
        {
            if (Plugin.CfgReadMenus == null || !Plugin.CfgReadMenus.Value) return;
            if (go == null || !go.activeInHierarchy) return;

            string body = Describe(go);
            if (string.IsNullOrEmpty(body)) return;
            string text = (prefix ?? "") + body;

            _lastGo = go;
            _lastText = text;
            _lastAt = Time.realtimeSinceStartup;
            Speech.Speak(text, true);
            Diag("[Narrator] " + text + " | " + PathOf(go.transform));
        }

        private static string Describe(GameObject go)
        {
            try
            {
                SaveSlotUI slot = go.GetComponent<SaveSlotUI>();
                if (slot == null) slot = go.GetComponentInParent<SaveSlotUI>();
                if (slot != null) return SaveSlotText(slot);

                TMP_InputField input = go.GetComponent<TMP_InputField>();
                if (input == null) input = go.GetComponentInParent<TMP_InputField>();
                if (input != null) return InputFieldText(input);

                MainUIButton main = go.GetComponent<MainUIButton>();
                if (main == null) main = go.GetComponentInParent<MainUIButton>();
                if (main != null)
                {
                    string label = MainUIButtonText(main.buttonType);
                    if (main.GetComponent<Selectable>() != null && !main.GetComponent<Selectable>().interactable)
                        label += "，不可用";
                    return label + "，按钮";
                }

                Selectable s = go.GetComponent<Selectable>();
                if (s == null) s = go.GetComponentInParent<Selectable>();

                if (s != null)
                {
                    string label = TextOf(s);
                    string role = RoleOf(s);

                    SettingsSelectionGroup group = s.GetComponentInParent<SettingsSelectionGroup>();
                    if (group != null)
                    {
                        string row = SettingsGroupName(group.type);
                        string option = SettingsOptionText(s);
                        if (string.IsNullOrEmpty(option)) label = row;
                        else label = row + "，" + option + (SettingsOptionSelected(group, s) ? "，已选中" : "");
                    }

                    SettingsSlider settingSlider = s.GetComponentInParent<SettingsSlider>();
                    if (settingSlider != null && string.IsNullOrEmpty(label))
                        label = SettingsSliderName(settingSlider.type);

                    MusicPlayerManager music = s.GetComponentInParent<MusicPlayerManager>();
                    if (music != null && s is Slider && string.IsNullOrEmpty(label))
                        label = "播放进度";

                    if (string.IsNullOrEmpty(label)) label = role;
                    else if (!string.IsNullOrEmpty(role)) label = label + "，" + role;

                    string prompt = ConfirmPrompt(go);
                    if (!string.IsNullOrEmpty(prompt) && !label.Contains(prompt))
                        label = prompt + "，" + label;

                    if (!s.interactable) label += "，不可用";
                    return label;
                }

                // 不是 Selectable 的焦点（极少数情况）：只读它自己子树里的可见文字。
                string text = OwnTextOf(go.transform);
                return string.IsNullOrEmpty(text) ? "控件" : text;
            }
            catch (Exception e)
            {
                Diag("[Narrator] Describe 失败: " + e.Message);
                return "控件";
            }
        }

        private static string RoleOf(Selectable s)
        {
            Toggle t = s as Toggle;
            if (t != null) return "开关，" + (t.isOn ? "开" : "关");

            Slider sl = s as Slider;
            if (sl != null) return "滑条，" + SliderValueText(sl);

            TMP_Dropdown dd = s as TMP_Dropdown;
            if (dd != null)
            {
                string cur = "";
                try
                {
                    if (dd.options != null && dd.value >= 0 && dd.value < dd.options.Count)
                        cur = Norm(dd.options[dd.value].text);
                }
                catch { }
                return string.IsNullOrEmpty(cur) ? "下拉框" : "下拉框，当前 " + cur;
            }

            if (s is Button) return "按钮";
            return "控件";
        }

        // ================= 剧情界面底部按钮 =================

        /// <summary>
        /// 剧情界面底部那排按钮多数是纯图标（TMP 里没有文字），但它们都带
        /// 游戏自己的 `MainUIButton.buttonType`。按这个枚举朗读对应动作，
        /// 不再统一念「按钮」。
        /// </summary>
        private static string MainUIButtonText(MainUIButtonType type)
        {
            switch (type)
            {
                case MainUIButtonType.Lock:         return "锁定界面";
                case MainUIButtonType.Save:         return "存档";
                case MainUIButtonType.Load:         return "读档";
                case MainUIButtonType.QuickSave:    return "快速存档";
                case MainUIButtonType.QuickLoad:    return "快速读档";
                case MainUIButtonType.Auto:         return "自动播放";
                case MainUIButtonType.Skip:         return "快进";
                case MainUIButtonType.Config:       return "系统设置";
                case MainUIButtonType.Log:          return "历史回顾";
                case MainUIButtonType.BackToTitle:  return "返回标题";
                case MainUIButtonType.Back:         return "返回";
                case MainUIButtonType.FastBack:     return "快退";
                case MainUIButtonType.BackToChoice: return "返回选项";
                case MainUIButtonType.BackToScene:  return "返回场景";
                case MainUIButtonType.NextScene:    return "下一场景";
                case MainUIButtonType.NextChoice:   return "下一选项";
                case MainUIButtonType.FlowChat:     return "流程图";
                case MainUIButtonType.VolumeConfig: return "音量设置";
                case MainUIButtonType.CVReplay:     return "重放语音";
                case MainUIButtonType.CVCollect:    return "收藏语音";
                case MainUIButtonType.NoUI:         return "隐藏界面";
                default:                            return "界面操作";
            }
        }

        // ================= 存读档 =================

        /// <summary>
        /// 确认框的问题文本。Yes / No 按钮自己子树里没有文字，问题在同一个
        /// ConfirmPanel 的 TMP 上；不带上它，玩家只会听到「是，按钮」。
        /// </summary>
        private static string ConfirmPrompt(GameObject go)
        {
            try
            {
                Transform t = go.transform;
                for (int up = 0; up < 5 && t != null; up++)
                {
                    if (t.gameObject.name == "ConfirmPanel")
                    {
                        TextMeshProUGUI[] all = t.GetComponentsInChildren<TextMeshProUGUI>(true);
                        string best = "";
                        for (int i = 0; i < all.Length; i++)
                        {
                            if (all[i] == null) continue;
                            string txt = Norm(all[i].text);
                            if (IsNoiseText(txt)) continue;
                            if (txt.Length > best.Length) best = txt;
                        }
                        return best;
                    }
                    t = t.parent;
                }
            }
            catch { }
            return "";
        }

        /// <summary>
        /// 存档槽标签。
        ///
        /// 反编译实查（0.1.0.4 对应当前 Steam 版本）：
        ///   · `SaveSlotUI.slotIndex` 是本页槽位号；
        ///   · `SaveSlotUI.idText` 是游戏生成的角标（`01-01` 这类）；
        ///   · `dateText` 是存档时间，空槽被 `SetAsEmpty()` 写成 `---`；
        ///   · `IsValidSave(SaveData)` 是 **private 且带参数**，不能直接调；
        ///   · 真正可靠的判断是 `SaveSceneController.GetDataBySlotIndex()`，
        ///     再用 `SaveData.saveTime` 是否为空判断有没有存档。
        ///
        /// 旧实现猜了三个不存在的字段（saveNameText / chapterText / saveTimeText），
        /// 所以空槽和真槽都只能退回子树文本。现在改成读游戏自己的数据：
        /// 空槽念「存档位 N，空存档位」，有存档念角标 + 章节 + 时间 + 存档时台词。
        /// </summary>
        private static string SaveSlotText(SaveSlotUI slot)
        {
            SaveSceneController controller = slot.GetComponentInParent<SaveSceneController>();
            SaveData data = null;
            try
            {
                if (controller != null)
                    data = controller.GetDataBySlotIndex(slot.slotIndex);
            }
            catch { }

            bool valid = data != null && !string.IsNullOrEmpty(data.saveTime);
            string name = SlotName(controller, slot);
            if (!valid)
                return name + "，空存档位";

            var parts = new List<string>();
            AddUnique(parts, ChapterTitle(data.tableIndex));
            AddUnique(parts, SaveData.FormatSaveTimeForDisplay(data.saveTime));

            string comment = Norm(data.currentDialogueText);
            if (comment.Length > 60) comment = comment.Substring(0, 60) + "…";
            AddUnique(parts, comment);

            if (parts.Count == 0)
                return name + "，有存档";

            return name + "，" + string.Join("，", parts.ToArray());
        }

        private static string SlotName(SaveSceneController controller, SaveSlotUI slot)
        {
            try
            {
                if (controller != null && controller.currentMode == SaveSceneController.Mode.QuickLoad)
                    return "快速存档位 " + (slot.slotIndex + 1).ToString("D2");

                string id = Norm(slot.idText != null ? slot.idText.text : "");
                if (id.Length > 0) return "存档位 " + id;
                return "存档位 " + (slot.slotIndex + 1);
            }
            catch { return "存档位"; }
        }

        private static readonly string[] ChapterTitles =
        {
            "序章", "第一章", "第二章", "第三章", "终章"
        };

        private static string ChapterTitle(int tableIndex)
        {
            if (tableIndex >= 0 && tableIndex < ChapterTitles.Length)
                return ChapterTitles[tableIndex];
            return "";
        }

        private static void AddUnique(List<string> parts, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (IsNoiseText(text)) return;
            for (int i = 0; i < parts.Count; i++)
                if (parts[i] == text) return;
            parts.Add(text);
        }

        // ================= 输入框 =================

        private static string InputFieldText(TMP_InputField inf)
        {
            string label = InputFieldLabel(inf);
            var sb = new StringBuilder();
            sb.Append(string.IsNullOrEmpty(label) ? "输入框" : label).Append("，输入框");

            string cur = Norm(inf.text);
            if (cur.Length > 0) sb.Append("，当前内容 ").Append(cur);
            else sb.Append("，当前为空");

            string ph = PlaceholderText(inf);
            if (cur.Length == 0 && ph.Length > 0) sb.Append("，提示 ").Append(ph);

            if (inf.characterLimit > 0 && inf.characterLimit <= 8)
                sb.Append("，最多 ").Append(inf.characterLimit).Append(" 个字");
            return sb.ToString();
        }

        private static Type _nameMgrType;
        private static bool _nameMgrProbed;
        private static FieldInfo _surnameField;
        private static FieldInfo _nameField;
        private static readonly Dictionary<int, string> _inputRoles = new Dictionary<int, string>();

        private static string InputFieldLabel(TMP_InputField inf)
        {
            string role = InputFieldRoleName(inf);
            if (role.Length > 0) return role;

            string ph = PlaceholderText(inf);
            if (ph.Length > 0) return ph;

            string row = RowTextOf(inf);
            if (row.Length > 0) return row;

            return "";
        }

        private static string InputFieldRoleName(TMP_InputField inf)
        {
            try
            {
                if (!_nameMgrProbed)
                {
                    _nameMgrProbed = true;
                    _nameMgrType = Type.GetType("NameInputManagerTMP, Assembly-CSharp");
                    if (_nameMgrType == null)
                    {
                        Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
                        for (int i = 0; i < all.Length && _nameMgrType == null; i++)
                        {
                            try { _nameMgrType = all[i].GetType("NameInputManagerTMP", false); }
                            catch { }
                        }
                    }
                    if (_nameMgrType != null)
                    {
                        _surnameField = _nameMgrType.GetField("surnameField1");
                        _nameField = _nameMgrType.GetField("nameField1");
                    }
                }
                if (_nameMgrType == null || _surnameField == null || _nameField == null) return "";

                int id = inf.GetInstanceID();
                string cached;
                if (_inputRoles.TryGetValue(id, out cached)) return cached;

                string role = "";
                UnityEngine.Object[] found = Resources.FindObjectsOfTypeAll(_nameMgrType);
                for (int i = 0; i < found.Length && role.Length == 0; i++)
                {
                    Component c = found[i] as Component;
                    if (c == null) continue;
                    if (ReferenceEquals(_surnameField.GetValue(c), inf)) role = "姓氏";
                    else if (ReferenceEquals(_nameField.GetValue(c), inf)) role = "名字";
                }
                _inputRoles[id] = role;
                return role;
            }
            catch { return ""; }
        }

        private static string PlaceholderText(TMP_InputField inf)
        {
            try
            {
                Graphic g = inf.placeholder;
                return g != null ? TextOn(g) : "";
            }
            catch { return ""; }
        }

        // ================= 标签 =================

        /// <summary>
        /// 标题环 / 确认框里纯图片按钮的「可见美术字 → 中文」。
        /// 这**不是**对象名朗读：按钮画面上写的就是 START / LOAD / EXIT 这些词。
        /// 依据见 UiNav 时代保留的实查记录：ClockwiseMenuController.Awake 的
        /// `SetButtonAction` 顺序与 probe 场景树里的对象名。
        /// </summary>
        private static readonly Dictionary<string, string> NameAlias =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Start",   "开始游戏" },
            { "Load",    "读取存档" },
            { "Gallery", "画廊" },
            { "Options", "系统设置" },
            { "Exit",    "退出游戏" },

            { "Yes",     "是" },
            { "No",      "否" },
            { "Confirm", "确定" },
            { "Cancel",  "取消" },

            { "Copy",     "复制存档" },
            { "Override", "覆盖存档" },
            { "Delete",   "删除存档" },

            // 存读档页签 / 翻页（美术字或纯图标）
            { "存档",     "存档页" },
            { "读档",     "读档页" },
            { "快速读档", "快速读档页" },
            { "流程图",   "流程图页" },
            { "PageUp",   "上一页" },
            { "PageDown", "下一页" },

            // 画廊 / 设置页签（美术字或纯图标）
            { "CG",       "CG 画廊" },
            { "视频",     "视频" },
            { "音乐",     "音乐" },
            { "语音",     "语音" },
            { "系统设置", "系统设置" },
            { "声音设置", "声音设置" },
            { "快捷键引导", "快捷键引导" },
            { "手柄引导", "手柄引导" },

            // 设置 / 画廊底部（文字画在图片上）
            { "返回游戏", "返回游戏" },
            { "恢复默认", "恢复默认设置" },
            { "返回标题", "返回标题" },
        };

        private static string TextOf(Selectable s)
        {
            string own = OwnTextOf(s.transform);
            if (own.Length > 0) return own;

            string alias;
            if (s.gameObject.name != null && NameAlias.TryGetValue(s.gameObject.name, out alias))
                return alias;

            string row = RowTextOf(s);
            if (row.Length > 0) return row;

            string gallery = GalleryItemLabel(s);
            if (gallery.Length > 0) return gallery;

            return "";
        }

        // ================= 设置 / 画廊标签 =================

        private static string SettingsGroupName(SettingsSelectionGroup.SettingType type)
        {
            switch (type)
            {
                case SettingsSelectionGroup.SettingType.Fullscreen:          return "显示模式";
                case SettingsSelectionGroup.SettingType.FastForwardMode:     return "未读文本快进";
                case SettingsSelectionGroup.SettingType.TwiceConfirmation:   return "是否开启二级确认";
                case SettingsSelectionGroup.SettingType.AutoFast:            return "是否自动跳过已读文本";
                case SettingsSelectionGroup.SettingType.IsSingleCVVolume:    return "单一语音音量";
                default:                                                     return "设置项";
            }
        }

        /// <summary>
        /// 设置选项的文字。选项按钮大多是纯美术字 / 图标，TMP 为空；
        /// 对象名是中文的「窗口模式按钮 / 全屏模式按钮 / 是按钮」，
        /// 去掉「模式」「按钮」后就是画面上显示的值，不是英文资源名。
        /// </summary>
        private static string SettingsOptionText(Selectable s)
        {
            string text = OwnTextOf(s.transform);
            if (!string.IsNullOrEmpty(text)) return text;

            try
            {
                string n = s.gameObject.name ?? "";
                n = n.Replace("模式按钮", "").Replace("按钮", "").Trim();
                return n;
            }
            catch { return ""; }
        }

        private static FieldInfo _lockedButtonField;
        private static bool _lockedButtonProbed;

        /// <summary>当前选项是不是该设置组已选中的那一项。</summary>
        private static bool SettingsOptionSelected(SettingsSelectionGroup group, Selectable s)
        {
            try
            {
                ButtonSelectionGroup bg = group.GetComponent<ButtonSelectionGroup>();
                if (bg == null) return false;

                if (!_lockedButtonProbed)
                {
                    _lockedButtonProbed = true;
                    _lockedButtonField = typeof(ButtonSelectionGroup).GetField(
                        "currentLockedButton", BindingFlags.Instance | BindingFlags.NonPublic);
                }
                if (_lockedButtonField == null) return false;

                object cur = _lockedButtonField.GetValue(bg);
                if (cur == null) return false;

                Component c = cur as Component;
                return c != null && (c.gameObject == s.gameObject || s.transform.IsChildOf(c.transform));
            }
            catch { return false; }
        }

        private static string SettingsSliderName(SettingType type)
        {            switch (type)
            {
                case SettingType.MusicVolume:            return "音乐音量";
                case SettingType.SFXVolume:              return "音效音量";
                case SettingType.CVVolume:               return "语音音量";
                case SettingType.TextSpeed:              return "文本显示速度";
                case SettingType.AutoSpeed:              return "自动播放速度";
                case SettingType.BGMVolume:              return "背景音乐音量";
                case SettingType.BackVolume:             return "返回音效音量";
                case SettingType.VideoVolume:            return "视频音量";
                case SettingType.CV1Volume:              return "角色一语音音量";
                case SettingType.CV2Volume:              return "角色二语音音量";
                case SettingType.OtherCVVolume:          return "其他角色语音音量";
                case SettingType.BGMDuringDialogueVolume:return "对话中背景音乐音量";
                default:                                 return "滑条";
            }
        }

        /// <summary>
        /// 画廊里的 CG / 视频按钮通常是纯缩略图，没有 TMP 文本。按游戏自己的
        /// 组列表给「CG 第 N 组 / 视频 第 N 项」，不念对象名。
        /// </summary>
        private static string GalleryItemLabel(Selectable s)
        {
            try
            {
                GroupedCGGalleryManager cg = s.GetComponentInParent<GroupedCGGalleryManager>();
                if (cg != null && cg.groups != null)
                {
                    for (int i = 0; i < cg.groups.Count; i++)
                    {
                        var group = cg.groups[i];
                        if (group == null || group.button == null) continue;
                        if (s.gameObject == group.button.gameObject
                            || s.transform.IsChildOf(group.button.transform))
                            return "CG 第 " + (i + 1) + " 组";
                    }
                }

                AnimationGalleryManager video = s.GetComponentInParent<AnimationGalleryManager>();
                if (video != null && video.animationButtons != null)
                {
                    for (int i = 0; i < video.animationButtons.Count; i++)
                    {
                        var entry = video.animationButtons[i];
                        if (entry == null || entry.button == null) continue;
                        if (s.gameObject == entry.button.gameObject
                            || s.transform.IsChildOf(entry.button.transform))
                            return "视频 第 " + (i + 1) + " 项";
                    }
                }
            }
            catch { }
            return "";
        }

        private static string Norm(string txt)
        {
            if (string.IsNullOrEmpty(txt)) return "";
            return txt.Replace("\n", " ").Replace("\r", " ").Replace("\t", " ").Trim();
        }

        /// <summary>控件自己子树里的文本（最多 3 段）。</summary>
        private static string OwnTextOf(Transform root)
        {
            var parts = new List<string>();
            try
            {
                TextMeshProUGUI[] all = root.GetComponentsInChildren<TextMeshProUGUI>(true);
                for (int i = 0; i < all.Length && parts.Count < 3; i++)
                {
                    if (all[i] == null) continue;
                    AddUnique(parts, Norm(all[i].text));
                }
                if (parts.Count == 0)
                {
                    Text[] legacy = root.GetComponentsInChildren<Text>(true);
                    for (int i = 0; i < legacy.Length && parts.Count < 3; i++)
                    {
                        if (legacy[i] == null) continue;
                        AddUnique(parts, Norm(legacy[i].text));
                    }
                }
            }
            catch { }
            return parts.Count == 0 ? "" : string.Join("，", parts.ToArray());
        }

        /// <summary>同一行里的标签文本（设置面板的滑条 / 开关靠这一层）。</summary>
        private static string RowTextOf(Selectable s)
        {
            try
            {
                Transform t = s.transform;
                for (int up = 0; up < 2 && t != null; up++)
                {
                    Transform p = t.parent;
                    if (p == null) break;
                    if (HasOtherSelectable(p, t)) return "";
                    string found = FirstTextOutside(p, t);
                    if (found.Length > 0) return found;
                    t = p;
                }
            }
            catch { }
            return "";
        }

        private static bool HasOtherSelectable(Transform parent, Transform exclude)
        {
            try
            {
                Selectable[] all = parent.GetComponentsInChildren<Selectable>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    Selectable s = all[i];
                    if (s == null) continue;
                    Transform t = s.transform;
                    if (t == exclude || t.IsChildOf(exclude)) continue;
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static string FirstTextOutside(Transform parent, Transform exclude)
        {
            try
            {
                var cands = new List<Component>();
                try { cands.AddRange(parent.GetComponentsInChildren<TextMeshProUGUI>(true)); } catch { }
                try { cands.AddRange(parent.GetComponentsInChildren<Text>(true)); } catch { }

                for (int i = 0; i < cands.Count; i++)
                {
                    Component c = cands[i];
                    if (c == null) continue;
                    if (!c.gameObject.activeInHierarchy) continue;

                    Transform tt = c.transform;
                    if (tt == exclude || tt.IsChildOf(exclude)) continue;

                    bool other = false;
                    Transform cur = tt;
                    while (cur != null && cur != parent)
                    {
                        if (cur.GetComponent<Selectable>() != null) { other = true; break; }
                        cur = cur.parent;
                    }
                    if (other) continue;

                    string txt = TextOn(c);
                    if (txt.Length > 0) return txt;
                }
            }
            catch { }
            return "";
        }

        private static string TextOn(Component c)
        {
            TMP_Text tmp = c as TMP_Text;
            if (tmp != null) return Norm(tmp.text);
            Text legacy = c as Text;
            if (legacy != null) return Norm(legacy.text);
            return "";
        }

        private static string SliderValueText(Slider sl)
        {
            if (sl.minValue >= -0.001f && sl.maxValue <= 1.001f)
                return Mathf.RoundToInt(Mathf.Clamp01(sl.value) * 100f) + "%";
            return Mathf.RoundToInt(sl.value) + " / " + Mathf.RoundToInt(sl.maxValue);
        }

        private static bool IsNoiseText(string text)
        {
            if (string.IsNullOrEmpty(text)) return true;
            string t = text.Trim().ToLowerInvariant();
            return t == "new text" || t == "text" || t == "button" || t == "000"
                || t == "--" || t == "no data" || t == "none" || t == "null";
        }

        // ================= 诊断 =================

        private static void Diag(string msg)
        {
            try
            {
                if (Plugin.CfgDiagLog != null && Plugin.CfgDiagLog.Value && Plugin.Log != null)
                    Plugin.Log.LogInfo(msg);
            }
            catch { }
        }

        private static string PathOf(Transform t)
        {
            try
            {
                var stack = new List<string>();
                Transform cur = t;
                int guard = 0;
                while (cur != null && guard++ < 10)
                {
                    stack.Add(cur.gameObject.name);
                    cur = cur.parent;
                }
                var sb = new StringBuilder();
                for (int i = stack.Count - 1; i >= 0; i--)
                {
                    if (sb.Length > 0) sb.Append('/');
                    sb.Append(stack[i]);
                }
                return sb.ToString();
            }
            catch { return "?"; }
        }
    }
}
