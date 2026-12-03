using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Scripting.APIUpdating;
using UnityEngine.UI;

namespace PMR
{
    /// <summary>Input UI glue only. The framework core owns command execution and runtime state.</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("PMR/CLI/CLI Runtime Helper")]
    [MovedFrom(true, sourceNamespace: "PMR", sourceAssembly: "PMR.UI.CLI", sourceClassName: "CLIRuntimeHelper")]
    public sealed class CLIRuntimeHelper : MonoBehaviour
    {
        [SerializeField] private TMP_InputField input;
        [SerializeField] private Button submitButton;
        [SerializeField] private TMP_Text hintText;
        [SerializeField] private TMP_Text outputText;
        [SerializeField, Tooltip("非命令文本交回原有输入逻辑；Helper 不发送网络消息，也不清空普通文本。")]
        private UnityEvent<string> onTextInput = new UnityEvent<string>();
        [SerializeField] private UnityEvent<string> onOutput = new UnityEvent<string>();
        [SerializeField] private UnityEvent<CliLogEntry> onLog = new UnityEvent<CliLogEntry>();
        private CLIRunTimeCore core;
        private readonly List<string> inputHistory = new List<string>();
        private int historyIndex;
        private string draft = string.Empty;
        private Coroutine focusRoutine;
        private bool uiListening;

        public UnityEvent<string> OnTextInput => onTextInput;
        public UnityEvent<string> OnOutput => onOutput;
        public UnityEvent<CliLogEntry> OnLog => onLog;
        public CliLogEntry LastLog { get; private set; }
        public CliExecutionResult LastExecution { get; private set; }
        public Task Pending => core?.Pending ?? Task.CompletedTask;

        public void Send() { if (input != null) Submit(input.text); }

        public void Submit(string text)
        {
            if (!isActiveAndEnabled || string.IsNullOrWhiteSpace(text) || input != null && input.wasCanceled) return;
            RecordInput(text);
            if (!TryHandle(text))
            {
                onTextInput.Invoke(text);
                QueueFocus();
                return;
            }
            if (input != null) input.SetTextWithoutNotify(string.Empty);
            RefreshHint();
            if (LastExecution != null && LastExecution.Completed && !LastExecution.Succeeded) SetHint(LastExecution.Message);
            QueueFocus();
        }

        /// <summary>Consumes slash input even when the command fails, so callers never forward it as ordinary text.</summary>
        public bool TryHandle(string text)
        {
            string command = text?.Trim();
            if (string.IsNullOrEmpty(command) || !command.StartsWith("/", StringComparison.Ordinal)) return false;
            if (!isActiveAndEnabled) { Fail("HELPER_DISABLED", "CLI 输入组件未启用。", false); return true; }
            RefreshCore();
            if (core == null) { Fail("RUNTIME_UNAVAILABLE", "CLI 核心尚未初始化。", true); return true; }
            LastExecution = core.Dispatch(command);
            return true;
        }

        public string[] Suggestions(string text)
        {
            if (!isActiveAndEnabled) return Array.Empty<string>();
            RefreshCore();
            return core?.Suggestions(text) ?? Array.Empty<string>();
        }

        private void RefreshCore()
        {
            var next = PMR_Framework.Instance?.CLI;
            if (next != null && next.IsDisposed) next = null;
            if (ReferenceEquals(core, next)) return;
            DetachCore();
            core = next;
            if (core != null)
            {
                core.Output += ForwardOutput;
                core.Logged += ForwardLog;
                core.Changed += RefreshHint;
            }
            RefreshHint();
        }

        private void DetachCore()
        {
            if (core == null) return;
            core.Output -= ForwardOutput;
            core.Logged -= ForwardLog;
            core.Changed -= RefreshHint;
            core = null;
        }

        private void ForwardOutput(string message)
        {
            if (outputText != null) outputText.text = message;
            onOutput.Invoke(message);
        }

        private void ForwardLog(CliLogEntry entry)
        {
            LastLog = entry;
            if (outputText != null) outputText.color = entry.Level == CliLogLevel.Error ? new Color(1f, .35f, .35f) :
                entry.Level == CliLogLevel.Warning ? new Color(1f, .75f, .25f) : Color.white;
            onLog.Invoke(entry);
        }

        public void CopyLastOutput()
        {
            if (LastLog != null) GUIUtility.systemCopyBuffer = LastLog.Message;
        }

        private void Fail(string code, string message, bool publish)
        {
            LastExecution = new CliExecutionResult { Code = code, Message = message, Completed = true };
            if (publish) { ForwardLog(new CliLogEntry(message, CliLogEntry.LevelForCode(code))); ForwardOutput(message); }
        }

        private void RefreshHint()
        {
            if (hintText == null) return;
            string text = input != null ? input.text : string.Empty;
            string[] suggestions = core?.Suggestions(text) ?? Array.Empty<string>();
            SetHint((core != null && core.AuthorityEnabled ? "[调试] " : string.Empty) +
                (suggestions.Length > 0 ? "Tab 补全：" + string.Join(" · ", suggestions.Take(3)) : "Enter 发送 · ↑↓ 历史 · /help 帮助"));
        }
        private void SetHint(string text) { if (hintText != null) hintText.text = text; }
        private void InputChanged(string text) => RefreshHint();

        private void RecordInput(string text)
        {
            inputHistory.Add(text);
            if (inputHistory.Count > 100) inputHistory.RemoveAt(0);
            historyIndex = inputHistory.Count;
            draft = string.Empty;
        }

        private void BindUI()
        {
            if (uiListening) return;
            if (input != null)
            {
                input.richText = false;
                input.onSubmit.AddListener(Submit);
                input.onValueChanged.AddListener(InputChanged);
            }
            if (submitButton != null) submitButton.onClick.AddListener(Send);
            uiListening = true;
        }
        private void UnbindUI()
        {
            if (!uiListening) return;
            if (input != null)
            {
                input.onSubmit.RemoveListener(Submit);
                input.onValueChanged.RemoveListener(InputChanged);
            }
            if (submitButton != null) submitButton.onClick.RemoveListener(Send);
            uiListening = false;
        }

        public void CompleteInput()
        {
            if (input == null || !isActiveAndEnabled) return;
            var suggestions = Suggestions(input.text);
            if (suggestions.Length == 0) return;
            input.text = suggestions[0] + " ";
            input.caretPosition = input.text.Length;
        }
        public void PreviousInput() => MoveHistory(-1);
        public void NextInput() => MoveHistory(1);
        private void MoveHistory(int direction)
        {
            if (input == null || !isActiveAndEnabled || inputHistory.Count == 0) return;
            if (historyIndex == inputHistory.Count) draft = input.text;
            historyIndex = Mathf.Clamp(historyIndex + direction, 0, inputHistory.Count);
            input.text = historyIndex == inputHistory.Count ? draft : inputHistory[historyIndex];
            input.caretPosition = input.text.Length;
        }
        private void OnGUI()
        {
            if (input == null || !input.isFocused || Event.current.type != EventType.KeyDown) return;
            switch (Event.current.keyCode)
            {
                case KeyCode.Tab: CompleteInput(); break;
                case KeyCode.UpArrow: PreviousInput(); break;
                case KeyCode.DownArrow: NextInput(); break;
                default: return;
            }
            Event.current.Use();
        }
        private void QueueFocus()
        {
            if (input == null || !isActiveAndEnabled) return;
            if (focusRoutine != null) StopCoroutine(focusRoutine);
            focusRoutine = StartCoroutine(FocusNextFrame());
        }
        private IEnumerator FocusNextFrame()
        {
            yield return null;
            if (input != null && isActiveAndEnabled) { input.Select(); input.ActivateInputField(); }
            focusRoutine = null;
        }
        private void OnEnable()
        {
            BindUI();
            RefreshCore();
            historyIndex = inputHistory.Count;
            draft = string.Empty;
            RefreshHint();
        }
        private void Update() => RefreshCore();
        private void OnDisable()
        {
            UnbindUI();
            DetachCore();
            if (focusRoutine != null) { StopCoroutine(focusRoutine); focusRoutine = null; }
        }
        private void OnDestroy() { UnbindUI(); DetachCore(); }
    }
}
