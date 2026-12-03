using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BelfryA11y
{
    /// <summary>
    /// 模态界面的统一键盘焦点桥（第 0 条纪律的 B 路线）。
    ///
    /// === 为什么需要这一层 ===
    ///
    /// 实机证明：游戏自己的标题菜单有焦点，但**存读档 / 设置 / 画廊**这些
    /// 面板的自动导航不完整：
    ///
    ///   · 存读档：页签 ↓ 会跳到 PageUp / 返回游戏，12 个存档槽不可达，
    ///     → / Tab 还会跑到底层 MainUI；
    ///   · 设置 / 画廊：控件多、行列混排，纯自动导航会出现跳项和焦点逃出。
    ///
    /// 所以按 B 路线补一个**只在面板打开期间生效**的焦点桥：
    ///
    ///   · 焦点仍然只存在 `EventSystem.currentSelectedGameObject` 里（游戏自己的）；
    ///   · 控件仍然用游戏自己的 `Selectable` / `Slider` / `SaveSlotUI`；
    ///   · 回车 / 空格仍然交给游戏自己的 `ISubmitHandler`，补丁不调用 `onClick`；
    ///   · 关闭面板立即撤掉，不留下任何模式开关或补丁专属状态。
    ///
    /// 统一键位：**上下移动控件，左右调整当前滑条**；左右不移动焦点。
    ///
    /// 为了不让游戏自己的自动导航和本层同时移动，只挡
    /// `StandaloneInputModule.SendMoveEventToSelectedObject`（方向导航），
    /// **不挡 submit**，也不改 `sendNavigationEvents`。
    /// </summary>
    internal static class MenuFocus
    {
        private static Transform _root;
        private static bool _active;

        private static FieldInfo _lockedButtonField;
        private static bool _lockedButtonProbed;
        private static bool _suppressSettingsRefresh;

        public static bool Active { get { return _active; } }

        /// <summary>设置项切换过程中，先在内部更新选项，再统一朗读新选项。</summary>
        public static bool SuppressSettingsRefresh { get { return _suppressSettingsRefresh; } }

        /// <summary>
        /// 设置项是「是 / 否」这类选项按钮组：按回车时如果当前项已经选中，
        /// 就切到下一项。否则玩家在「自动跳过已读文本，是，已选中」上按回车
        /// 什么也不会发生，像是开关坏了。
        /// </summary>
        public static bool TryToggleSettings(ButtonSelectionGroup group, SelectionButton target)
        {
            try
            {
                if (group == null || target == null) return false;
                if (group.GetComponent<SettingsSelectionGroup>() == null) return false;

                if (!_lockedButtonProbed)
                {
                    _lockedButtonProbed = true;
                    _lockedButtonField = typeof(ButtonSelectionGroup).GetField(
                        "currentLockedButton", BindingFlags.Instance | BindingFlags.NonPublic);
                }
                if (_lockedButtonField == null) return false;

                SelectionButton current = _lockedButtonField.GetValue(group) as SelectionButton;
                if (current != target) return false;

                List<SelectionButton> buttons = group.buttonsInGroup;
                if (buttons == null || buttons.Count < 2) return false;

                int index = buttons.IndexOf(target);
                if (index < 0) return false;

                int next = (index + 1) % buttons.Count;
                _suppressSettingsRefresh = true;
                try { group.SetSelectedByIndex(next); }
                finally { _suppressSettingsRefresh = false; }

                // 把焦点移到新选项上，朗读才会说「否，已选中」而不是停在旧项。
                SelectionButton nextButton = buttons[next];
                if (nextButton != null) Focus(nextButton.GetComponent<Selectable>());
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// 存档覆盖 / 读档确认框打开时，把方向键还给游戏自己的 ConfirmPanel 导航。
        /// </summary>
        public static bool ConfirmOpen
        {
            get
            {
                try
                {
                    ConfirmPanel c = ConfirmPanel.Instance;
                    return c != null && c.IsVisible;
                }
                catch { return false; }
            }
        }

        /// <summary>
        /// 画廊的 CG / 视频放大层打开时，焦点由游戏自己的
        /// `GroupedCGGalleryManager` / `AnimationGalleryManager` 管理。
        /// </summary>
        public static bool OverlayOpen
        {
            get
            {
                try
                {
                    if (_root == null || _root.gameObject.name != "Gallery") return false;

                    GroupedCGGalleryManager cg = UnityEngine.Object.FindObjectOfType<GroupedCGGalleryManager>();
                    if (cg != null && cg.HasOpenDetailLayer) return true;

                    AnimationGalleryManager video = UnityEngine.Object.FindObjectOfType<AnimationGalleryManager>();
                    if (video != null && video.HasOpenDetailLayer) return true;
                }
                catch { }
                return false;
            }
        }

        public static void Tick()
        {
            try
            {
                EventSystem es = EventSystem.current;
                if (es == null)
                {
                    _active = false;
                    _root = null;
                    return;
                }

                GameObject cur = es.currentSelectedGameObject;
                Transform root = FindRoot(cur);
                if (root == null)
                {
                    // 焦点暂时为空 / 在面板外时，只要之前的面板还开着，就继续接管。
                    if (_root != null && _root.gameObject.activeInHierarchy) root = _root;
                    else
                    {
                        _active = false;
                        _root = null;
                        return;
                    }
                }

                if (!_active || root != _root)
                {
                    _active = true;
                    _root = root;
                    Diag("进入面板 " + root.gameObject.name + "，建立焦点桥。");
                    EnsureFocus(root);
                }

                // 确认框 / 画廊放大层自己管理焦点，不要抢。
                if (ConfirmOpen || OverlayOpen) return;

                // 焦点被游戏自己的 GlobalFocusFixer 或鼠标带到面板外：拉回来。
                cur = es.currentSelectedGameObject;
                if (cur == null || !cur.transform.IsChildOf(_root))
                {
                    if (BuildList(_root).Count == 0)
                    {
                        // 面板只剩一个不可见的空壳（例如设置被关闭但根节点未停用），
                        // 不要再拦标题菜单的方向键。
                        _active = false;
                        _root = null;
                        return;
                    }
                    EnsureFocus(_root);
                    return;
                }

                if (KeyEdge.Pressed(KeyCode.DownArrow))
                {
                    Diag("方向键 +1，控件数=" + BuildList(_root).Count);
                    Move(1);
                }
                else if (KeyEdge.Pressed(KeyCode.UpArrow))
                {
                    Diag("方向键 -1，控件数=" + BuildList(_root).Count);
                    Move(-1);
                }
                else if (KeyEdge.Pressed(KeyCode.LeftArrow))
                {
                    Adjust(-1f);
                }
                else if (KeyEdge.Pressed(KeyCode.RightArrow))
                {
                    Adjust(1f);
                }
                else if (KeyEdge.Pressed(KeyCode.Return) || KeyEdge.Pressed(KeyCode.Space))
                {
                    ActivateTabIfCurrent(cur);
                }
            }
            catch (Exception e) { Diag("Tick 异常: " + e.Message); }
        }

        /// <summary>从当前焦点向上找本补丁接管的三个模态面板根。</summary>
        private static Transform FindRoot(GameObject go)
        {
            try
            {
                if (go == null) return null;
                Transform t = go.transform;
                for (int up = 0; up < 10 && t != null; up++)
                {
                    string n = t.gameObject.name;
                    if ((n == "SaveAndLoad" || n == "SettingPanel" || n == "Gallery")
                        && t.GetComponent<UIAutoFocusOnEnable>() != null)
                        return t;
                    t = t.parent;
                }
            }
            catch { }
            return null;
        }

        private static void Diag(string msg)
        {
            try
            {
                if (Plugin.CfgDiagLog != null && Plugin.CfgDiagLog.Value && Plugin.Log != null)
                    Plugin.Log.LogInfo("[MenuFocus] " + msg);
            }
            catch { }
        }

        private static void EnsureFocus(Transform root)
        {
            try
            {
                if (root == null) return;
                EventSystem es = EventSystem.current;
                if (es == null) return;

                GameObject cur = es.currentSelectedGameObject;
                if (cur != null && cur.transform.IsChildOf(root)) return;

                List<Selectable> list = BuildList(root);
                if (list.Count == 0) return;
                Focus(list[0]);
            }
            catch { }
        }

        private static void Move(int dir)
        {
            List<Selectable> list = BuildList(_root);
            if (list.Count == 0) return;

            EventSystem es = EventSystem.current;
            GameObject cur = es != null ? es.currentSelectedGameObject : null;
            int idx = -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].gameObject == cur) { idx = i; break; }
            }

            if (idx < 0) idx = 0;
            else idx = (idx + dir + list.Count) % list.Count;

            Focus(list[idx]);
        }

        private static void Focus(Selectable s)
        {
            if (s == null) return;
            try
            {
                EventSystem es = EventSystem.current;
                if (es == null) return;
                es.SetSelectedGameObject(null);
                es.SetSelectedGameObject(s.gameObject);
                s.Select();
            }
            catch { }
        }

        /// <summary>
        /// 页签的 Button 在部分面板里收不到 uGUI submit（鼠标可点、键盘回车无效），
        /// 这里显式触发游戏自己的 `Button.onClick`。同一页签再点一次在
        /// `TabGroupController` 里是幂等的（只重新激活当前面板）。
        /// </summary>
        private static void ActivateTabIfCurrent(GameObject go)
        {
            if (go == null) return;
            try
            {
                Transform parent = go.transform.parent;
                if (parent == null || parent.gameObject.name != "Tabs") return;

                Button button = go.GetComponent<Button>();
                if (button == null) return;
                if (!button.IsInteractable()) return;

                button.onClick.Invoke();
            }
            catch { }
        }

        /// <summary>
        /// 左右只调滑条，不移动焦点。没有滑条时什么都不做 —— 存读档、设置、
        /// 画廊都用同一套键位语义。
        /// </summary>
        private static void Adjust(float dir)
        {
            try
            {
                EventSystem es = EventSystem.current;
                if (es == null) return;
                GameObject go = es.currentSelectedGameObject;
                if (go == null) return;

                Slider slider = go.GetComponent<Slider>();
                if (slider == null) slider = go.GetComponentInParent<Slider>();
                if (slider == null) return;

                float step = (slider.maxValue - slider.minValue) / 20f;
                if (slider.wholeNumbers) step = Mathf.Max(1f, Mathf.Round(step));
                float value = Mathf.Clamp(slider.value + dir * step, slider.minValue, slider.maxValue);
                if (Mathf.Approximately(value, slider.value)) return;

                slider.value = value;
                UiNarrator.RefreshCurrent(go, "");
            }
            catch { }
        }

        /// <summary>
        /// 本面板里游戏自己的可用控件。页签排最前、底部按钮排最后，
        /// 其余按屏幕位置（先上后下、同行先左后右）。每次移动重建，切页后自动生效。
        /// </summary>
        private static List<Selectable> BuildList(Transform root)
        {
            var items = new List<Selectable>();
            if (root == null) return items;

            try
            {
                Selectable[] all = root.GetComponentsInChildren<Selectable>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    Selectable s = all[i];
                    if (s == null || !s.gameObject.activeInHierarchy) continue;
                    if (!s.IsInteractable()) continue;
                    if (s is Scrollbar) continue;
                    items.Add(s);
                }
                items.Sort(Compare);
            }
            catch { }
            return items;
        }

        private static int Compare(Selectable a, Selectable b)
        {
            int pa = Priority(a), pb = Priority(b);
            if (pa != pb) return pa.CompareTo(pb);

            // 严格字典序：行、左、层级路径。不要用「近似相等」分支。
            int ra = Row(a), rb = Row(b);
            if (ra != rb) return rb.CompareTo(ra);
            int la = Left(a), lb = Left(b);
            if (la != lb) return la.CompareTo(lb);
            return string.CompareOrdinal(Path(a), Path(b));
        }

        private static int Priority(Selectable s)
        {
            string p = ParentName(s, 1);
            if (p == "Tabs") return 0;
            if (p == "SaveSlots") return 1;
            if (p == "SaveControl") return 2;
            if (p == "PageControl") return 3;
            // 底部按钮永远最后；设置行、画廊网格等排它前面。
            if (p == "BottomButtons") return 5;
            return 4;
        }

        private static string ParentName(Selectable s, int depth)
        {
            try
            {
                Transform t = s.transform;
                for (int i = 0; i < depth && t != null; i++) t = t.parent;
                return t != null ? t.gameObject.name : "";
            }
            catch { return ""; }
        }

        private static readonly Vector3[] Corners = new Vector3[4];

        private static int Row(Selectable s)
        {
            try
            {
                RectTransform rt = s.transform as RectTransform;
                if (rt == null) return 0;
                rt.GetWorldCorners(Corners);
                return Mathf.RoundToInt(Mathf.Max(Corners[1].y, Corners[2].y) / 4f);
            }
            catch { return 0; }
        }

        private static int Left(Selectable s)
        {
            try
            {
                RectTransform rt = s.transform as RectTransform;
                if (rt == null) return 0;
                rt.GetWorldCorners(Corners);
                return Mathf.RoundToInt(Mathf.Min(Corners[0].x, Corners[1].x) / 4f);
            }
            catch { return 0; }
        }

        private static string Path(Selectable s)
        {
            try
            {
                var parts = new List<string>();
                Transform t = s.transform;
                for (int i = 0; i < 6 && t != null; i++)
                {
                    parts.Add(t.GetSiblingIndex().ToString("D3"));
                    t = t.parent;
                }
                parts.Reverse();
                return string.Join("/", parts.ToArray());
            }
            catch { return ""; }
        }
    }
}
