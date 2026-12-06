using System.Runtime.InteropServices;
using KeyHolder.Desktop.Services.Native;

namespace KeyHolder.Desktop.Services;

/// <summary>
/// Types text as Unicode key events (KEYEVENTF_UNICODE): one key-down and one key-up per UTF-16 code unit.
/// Only characters are sent. The event buffer is cleared right after the call and a short count is never retried.
/// </summary>
internal sealed class WindowsKeyboardInputService : IKeyboardInputService
{
    public TextInputResult SendUnicodeText(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return new TextInputResult(0, 0);
        }

        var inputs = new NativeMethods.Input[text.Length * 2];

        try
        {
            for (var index = 0; index < text.Length; index++)
            {
                inputs[index * 2] = CreateEvent(text[index], keyUp: false);
                inputs[(index * 2) + 1] = CreateEvent(text[index], keyUp: true);
            }

            var sent = NativeMethods.SendInput(
                (uint)inputs.Length,
                inputs,
                Marshal.SizeOf<NativeMethods.Input>());

            return new TextInputResult((int)sent, inputs.Length);
        }
        finally
        {
            // The scan-code field holds the typed characters; do not leave them in the buffer.
            Array.Clear(inputs);
        }
    }

    private static NativeMethods.Input CreateEvent(char character, bool keyUp) =>
        new()
        {
            Type = NativeMethods.InputKeyboard,
            Union = new NativeMethods.InputUnion
            {
                Keyboard = new NativeMethods.KeyboardInput
                {
                    VirtualKey = 0,
                    ScanCode = character,
                    Flags = NativeMethods.KeyEventUnicode | (keyUp ? NativeMethods.KeyEventKeyUp : 0),
                },
            },
        };
}