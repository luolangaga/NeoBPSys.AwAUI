using AwAUI;
using AwAUI.UI;
using System.ComponentModel;
using F = AwA.FluentUI;

namespace NeoBPSys.AwAUI;

/// <summary>
/// Shared native Fluent ContentDialog prompt factory (the "警告 / 是否确认退出" command-bar style).
/// Builds F.ContentDialog with native Title + body Content + Primary/Secondary/Close command buttons,
/// DefaultButton = Primary. Actions run inside the native command button click events guarded by a
/// one-shot flag so callbacks run exactly once regardless of unmount timing. Legacy button IDs are
/// stamped onto the real native command button Elements via attribute overrides so existing
/// pointer-based proofs and harnesses keep working unchanged.
/// </summary>
public static class NativePromptDialogs
{
    public sealed class Prompt
    {
        public string Token { get; } = "np-" + Guid.NewGuid().ToString("N");
        public string Title { get; init; } = "";
        public object? Content { get; init; }
        public string? PrimaryText { get; init; }
        public string? SecondaryText { get; init; }
        public string? CloseText { get; init; }
        public F.ContentDialogButton DefaultButton { get; init; } = F.ContentDialogButton.Primary;
        public bool IsPrimaryEnabled { get; init; } = true;
        public bool LightDismiss { get; init; }
        public double? Width { get; init; }
        /// <summary>Optional validation run before closing: return false to set CancelEventArgs.Cancel and keep dialog open.</summary>
        public Func<bool>? ValidatePrimary { get; init; }
        public Action? OnPrimary { get; init; }
        public Action? OnSecondary { get; init; }
        public Action? OnClose { get; init; }
        public string? PrimaryId { get; init; }
        public string? SecondaryId { get; init; }
        public string? CloseId { get; init; }
        public bool Handled { get; set; }
    }

    public static F.ContentDialog Build(
        Prompt spec,
        bool isOpen,
        Action<bool> onIsOpenChanged,
        Action dismiss,
        Func<UIRoot?> rootGetter,
        Action? onClosed = null)
    {
        void Post(Action action)
        {
            var dispatcher = rootGetter()?.Host?.Dispatcher;
            if (dispatcher is not null) dispatcher.Post(action);
            else action();
        }

        // Never unmount or mutate open state inside Fluent's button OnClick dispatch: cancel this click and
        // close from the dispatcher queue so Modal.Root runs its normal Hide / focus-restore / Closed cycle.
        void Begin(CancelEventArgs e, Action? action)
        {
            if (spec.Handled) return;
            spec.Handled = true;
            e.Cancel = true;
            Post(() =>
            {
                dismiss();
                action?.Invoke();
            });
        }

        var dialog = new F.ContentDialog
        {
            Title = string.IsNullOrEmpty(spec.Title) ? null : spec.Title,
            Content = spec.Content,
            PrimaryButtonText = spec.PrimaryText,
            SecondaryButtonText = spec.SecondaryText,
            CloseButtonText = spec.CloseText,
            DefaultButton = spec.DefaultButton,
            IsPrimaryButtonEnabled = spec.IsPrimaryEnabled,
            IsLightDismissEnabled = spec.LightDismiss,
            IsOpen = isOpen,
            Width = spec.Width,
            Attributes = new AttributeDictionary { ["data-native-prompt"] = spec.Token },
            PrimaryButtonClick = e =>
            {
                if (spec.Handled) return;
                if (spec.ValidatePrimary != null && !spec.ValidatePrimary())
                {
                    e.Cancel = true;
                    return;
                }
                Begin(e, spec.OnPrimary);
            },
            SecondaryButtonClick = e => Begin(e, spec.OnSecondary),
            CloseButtonClick = e => Begin(e, spec.OnClose),
            IsOpenChanged = value => onIsOpenChanged(value),
            Closed = _ => onClosed?.Invoke()
        };
        if (isOpen) ScheduleStamp(spec, rootGetter);
        return dialog;
    }

    public static void ScheduleStamp(Prompt spec, Func<UIRoot?> rootGetter)
    {
        if (spec.Handled) return;
        if (rootGetter() is { } root) root.RequestAfterLayout(() => Stamp(spec, rootGetter()));
        // Second pass covers async portal mount / open transition frames.
        if (rootGetter()?.Host?.Dispatcher is { } dispatcher)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(90);
                dispatcher.Post(() => { if (!spec.Handled) Stamp(spec, rootGetter()); });
            });
        }
    }

    public static void Stamp(Prompt spec, UIRoot? root)
    {
        if (root?.RootElement is not { IsAttached: true } rootElement) return;
        Element? panel = null;
        foreach (var el in Walk(rootElement))
        {
            if (el.GetAttribute("data-native-prompt") == spec.Token)
            {
                panel = el;
                break;
            }
        }
        if (panel is null) return;
        var buttons = new List<Element>();
        foreach (var el in Walk(panel))
        {
            if (el.HasClass("af-dialog-command")) buttons.Add(el);
        }
        int index = 0;
        void StampOne(string? text, string? id)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (index < buttons.Count && !string.IsNullOrEmpty(id))
            {
                var b = buttons[index];
                if (b.GetAttribute("id") != id)
                    b.SetAttributeOverride("id", id);
            }
            index++;
        }
        StampOne(spec.PrimaryText, spec.PrimaryId);
        StampOne(spec.SecondaryText, spec.SecondaryId);
        StampOne(spec.CloseText, spec.CloseId);
    }

    static IEnumerable<Element> Walk(Element parent)
    {
        var stack = new Stack<Element>();
        stack.Push(parent);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current.HasClass("fw-page-exit")) continue;
            yield return current;
            for (int i = current.Children.Count - 1; i >= 0; i--)
            {
                var child = current.Children[i];
                if (child is not null) stack.Push(child);
            }
        }
    }
}
