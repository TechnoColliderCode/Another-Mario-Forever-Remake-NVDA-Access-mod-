using System.Runtime.InteropServices;

namespace AmfrAccess;

/// <summary>
/// Speaks through NVDA (controller client DLL) and falls back to Windows SAPI.
/// </summary>
internal sealed class Speaker
{
    [DllImport("nvdaControllerClient.dll", CharSet = CharSet.Unicode)]
    private static extern int nvdaController_speakText(string text);

    [DllImport("nvdaControllerClient.dll")]
    private static extern int nvdaController_cancelSpeech();

    [DllImport("nvdaControllerClient.dll")]
    private static extern int nvdaController_testIfRunning();

    private readonly object _lock = new();
    private dynamic? _sapi;
    private bool _nvdaDllMissing;

    public void Announce(string text, bool interrupt = true)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        lock (_lock)
        {
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {text}");
            Speak(text, interrupt);
        }
    }

    public void Silence()
    {
        lock (_lock)
        {
            try
            {
                if (!_nvdaDllMissing && nvdaController_testIfRunning() == 0)
                {
                    nvdaController_cancelSpeech();
                    return;
                }
            }
            catch
            {
                _nvdaDllMissing = true;
            }

            try
            {
                _sapi ??= CreateSapi();
                _sapi?.Speak("", 3);
            }
            catch
            {
                // Nothing else to do.
            }
        }
    }

    private void Speak(string text, bool interrupt)
    {
        try
        {
            if (!_nvdaDllMissing && nvdaController_testIfRunning() == 0)
            {
                if (interrupt)
                    nvdaController_cancelSpeech();
                if (nvdaController_speakText(text) == 0)
                    return;
            }
        }
        catch (DllNotFoundException)
        {
            _nvdaDllMissing = true;
        }
        catch (EntryPointNotFoundException)
        {
            _nvdaDllMissing = true;
        }
        catch
        {
            // Fall through to SAPI.
        }

        try
        {
            _sapi ??= CreateSapi();
            if (_sapi != null)
            {
                // 3 = SVSFlagsAsync | SVSFPurgeBeforeSpeak
                _sapi.Speak(text, 3);
            }
        }
        catch
        {
            // No speech available.
        }
    }

    private static dynamic? CreateSapi()
    {
        try
        {
            Type? type = Type.GetTypeFromProgID("SAPI.SpVoice");
            if (type == null)
                return null;
            return Activator.CreateInstance(type);
        }
        catch
        {
            return null;
        }
    }
}
