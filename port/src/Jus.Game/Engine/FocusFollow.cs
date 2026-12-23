namespace Jus.Game.Engine;

/// <summary>
/// When a focus skin (ALWidgetBase::RegistSkin 0x021B3B7C) goes to a widget. SetState FUN_021B59A4 only asks for it, on a
/// widget without children that newly gets flag 1, or flag 2 while it has flag 1: widget +0xB0 = 1, skin +0x98 = widget.
/// The widget's own update 0x021B54C4 then calls the skin (FUN_021B89F8) once, before it looks at its shortcut keys, and
/// only if no other widget asked later. So what the scene's follow function finds, above all the input lock
/// (FUN_021B712C), is the state after the frame's pad and touch messages: a press in the same frame silences its SE.
/// </summary>
public sealed class FocusFollow<T> where T : class
{
    private T? _next;                    // skin +0x98
    private bool _jump = true;           // skin +0xB8, set by the skin's constructors (0x021B88A4)

    public void Request(T widget) => _next = widget;

    /// <summary>Call after the pad and touch messages. <paramref name="follow"/> gets the widget and whether the skin
    /// has to jump there (its first call).</summary>
    public void Update(Action<T, bool> follow)
    {
        if (_next is not { } w) return;
        _next = null;
        bool jump = _jump;
        _jump = false;
        follow(w, jump);
    }
}
