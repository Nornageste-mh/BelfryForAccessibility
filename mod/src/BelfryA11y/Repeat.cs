using System;
using System.Collections.Generic;

namespace BelfryA11y
{
    /// <summary>
    /// 重读缓冲区 —— 本补丁里**唯一**允许更新「重读内容」的地方。
    ///
    /// === 本作为什么必须单独把这件事写成一条纪律 ===
    ///
    /// 《钟塔》0.1.0.1 的复盘原文：
    ///
    /// &gt; 根因是「重读缓冲区」的覆盖面不全 —— 上一作把所有朗读都收进唯一出口，
    /// &gt; 这一作有地方绕过了它……**选项播报绕过了缓冲区**，
    /// &gt; 所以停在选项上按退格什么也念不出来。
    ///
    /// 结论不是「再补三个调用点」，而是**把缓冲区收成唯一出口**。
    /// 这一版按 A11yFramework 0.2.7 的语义重写：
    ///
    ///   · 只有**剧情文本**与**选项**可以进缓冲区；
    ///   · 菜单焦点、状态提示（「已选择 2」「界面已更新」）、
    ///     表情贴纸提示等一律只走 <see cref="Speech"/>，不进缓冲区；
    ///   · 有配音的剧情行**只记不念**，但仍要能被退格翻回来；
    ///   · 临时内容（选项）用 Push / Drop 成对管理，选项消失后旧选项不能复活。
    ///
    /// === 三条规则（来自两次实机复盘）===
    ///
    ///   1. **凡是玩家可能想重听的东西，都要进缓冲区** —— 包括**有配音的行**。
    ///      补丁只是不自动念它，玩家主动按重读键仍然要能听到。
    ///   2. **临时内容要能失效** —— 选项被清掉之后不能再念那几个已经不存在的选项。
    ///      所以用 Push / Drop 成对出现，并在清掉时 Forget 掉对应文本。
    ///   3. **重读是玩家的主动请求** —— 直接走 Speech，
    ///      **不经过任何去重与排队**，否则「刚念完马上再听一遍」这个正当操作会被吃掉。
    /// </summary>
    internal static class Repeat
    {
        private const int MaxHistory = 4;

        private static readonly List<string> _history = new List<string>();
        private static string _priority = "";
        private static string _priorityTag = "";

        /// <summary>当前按重读键会念出来的内容（诊断与测试用）。</summary>
        internal static string Current
        {
            get
            {
                if (_priority.Length > 0) return _priority;
                return _history.Count > 0 ? _history[_history.Count - 1] : "";
            }
        }

        /// <summary>缓冲区里有没有内容（重读键要不要去捞屏幕上的兜底文本）。</summary>
        internal static bool HasContent
        {
            get { return _priority.Length > 0 || _history.Count > 0; }
        }

        /// <summary>缓冲区里有没有临时优先项（选项那类）。</summary>
        internal static bool HasPriority { get { return _priority.Length > 0; } }

        /// <summary>
        /// 播报 + 进缓冲区。**剧情台词的朗读都该走这里** ——
        /// 直接调 `Speech.Speak` 会让「念过什么」和「能重念什么」分成两份名单。
        /// </summary>
        internal static void Say(string text, bool interrupt = true)
        {
            Note(text);
            Speech.Speak(text, interrupt);
        }

        /// <summary>
        /// 只进缓冲区、不播报（「只记不念」）：
        /// 有配音的行、快进经过的行 —— 它们不自动朗读，但必须能被重读键翻回来。
        /// </summary>
        internal static void Note(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (_history.Count > 0 && _history[_history.Count - 1] == text) return;
            _history.Add(text);
            while (_history.Count > MaxHistory) _history.RemoveAt(0);
        }

        /// <summary>
        /// 临时优先项（选项列表这类）：**进缓冲区并播报，且在重读时优先于台词**。
        /// **必须与 <see cref="Drop"/> 成对出现。**
        ///
        /// 语义与 A11yFramework 保持一致：本方法是「入缓冲区 + 自己播报」。
        /// 只记不念的场合请用 <see cref="Note"/>；不要改这里的语义。
        /// </summary>
        internal static void Push(string text, string tag, bool interrupt = true)
        {
            if (string.IsNullOrEmpty(text)) return;
            _priority = text;
            _priorityTag = tag ?? "";
            Note(text);
            Speech.Speak(text, interrupt);
        }

        /// <summary>
        /// 撤销临时优先项（选完了 / 段落结束了），缓冲区**退回台词**。
        /// tag 不匹配就不动 —— 防止晚到的 Drop 把新推上来的那一项顶掉。
        /// </summary>
        internal static void Drop(string tag)
        {
            if (_priority.Length == 0) return;
            if (!string.IsNullOrEmpty(tag) && _priorityTag != tag) return;
            _priority = "";
            _priorityTag = "";
        }

        /// <summary>
        /// 从历史里删掉一段已经失效的文本（选项被清掉时用）。
        ///
        /// `Drop` 只清优先项，历史里仍留着那一批选项；若不删，选项消失后
        /// 按重读仍会念出已经不存在的选项。只删**最后一条**匹配，
        /// 不动更早的同名剧情行。
        /// </summary>
        internal static void Forget(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            for (int i = _history.Count - 1; i >= 0; i--)
            {
                if (_history[i] == text)
                {
                    _history.RemoveAt(i);
                    return;
                }
            }
        }

        /// <summary>重读。空缓冲区时**如实说明**，不静默吞掉。</summary>
        internal static bool Again()
        {
            string text = Current;
            if (string.IsNullOrEmpty(text))
            {
                Speech.Speak("还没有可以重读的内容。", true);
                return false;
            }
            Speech.Speak(text, true);
            return true;
        }

        internal static void Clear()
        {
            _history.Clear();
            _priority = "";
            _priorityTag = "";
        }
    }
}
