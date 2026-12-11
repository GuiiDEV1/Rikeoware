using System;
using System.IO;
using System.Media;
using System.Threading.Tasks;

namespace Rikeoware.Services;

public sealed class AudioFeedbackService
{
    private readonly SettingsService? _settings;
    private readonly LogService? _log;

    public AudioFeedbackService(SettingsService? settings = null, LogService? log = null)
    {
        _settings = settings;
        _log = log;
    }

    public void PlaySuccessChime()
    {
        if (_settings?.Current.SoundEffectsEnabled == false) return;
        Task.Run(() =>
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    SystemSounds.Asterisk.Play();
                }
            }
            catch (Exception ex)
            {
                _log?.Warning($"AudioFeedback: falha ao reproduzir som de sucesso ({ex.Message}).");
            }
        });
    }

    public void PlayErrorChime()
    {
        if (_settings?.Current.SoundEffectsEnabled == false) return;
        Task.Run(() =>
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    SystemSounds.Hand.Play();
                }
            }
            catch (Exception ex)
            {
                _log?.Warning($"AudioFeedback: falha ao reproduzir som de erro ({ex.Message}).");
            }
        });
    }

    public void PlayRepairChime()
    {
        if (_settings?.Current.SoundEffectsEnabled == false) return;
        Task.Run(() =>
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    SystemSounds.Exclamation.Play();
                }
            }
            catch (Exception ex)
            {
                _log?.Warning($"AudioFeedback: falha ao reproduzir som de reparo ({ex.Message}).");
            }
        });
    }
}
