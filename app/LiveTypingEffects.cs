using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private readonly Dictionary<string, SoundPlayer> typingPlayers = new Dictionary<string, SoundPlayer>();
        private SoundPlayer lastTypingPlayer;
        private int typingFeedbackDone, typingFeedbackErrors;
        private bool hasTypingFeedback;
        private long lastTypingBlip;

        private bool TypingVisualEffectsEnabled { get { return library.B("typingVisualEffects", true); } }
        private bool TypingSoundsEnabled { get { return library.B("typingSounds"); } }

        private void ResetTypingEffectAudio()
        {
            hasTypingFeedback = false;
            lastTypingBlip = 0;
        }

        private void UpdateTypingEffectAudio(int done, int errors, bool paused)
        {
            bool hit = hasTypingFeedback && done > typingFeedbackDone && errors >= typingFeedbackErrors;
            bool miss = hasTypingFeedback && errors > typingFeedbackErrors && done >= typingFeedbackDone;
            hasTypingFeedback = true;
            typingFeedbackDone = done;
            typingFeedbackErrors = errors;
            if (paused || !TypingSoundsEnabled) return;
            if (miss) PlayTypingSound("boom");
            else if (hit && Stopwatch.GetTimestamp() - lastTypingBlip >= Stopwatch.Frequency / 14)
            {
                lastTypingBlip = Stopwatch.GetTimestamp();
                PlayTypingSound("blip");
            }
        }

        private void CompleteTypingEffectAudio()
        {
            if (TypingSoundsEnabled) PlayTypingSound("fireworks");
        }

        private void PlayTypingSound(string name)
        {
            SoundPlayer player;
            if (!typingPlayers.TryGetValue(name, out player))
            {
                Stream stream = typeof(LiveStudio).Assembly.GetManifestResourceStream("TouchTyping.Sound." + name + ".wav");
                if (stream == null) return;
                player = new SoundPlayer(stream);
                try { player.Load(); }
                catch (Exception error)
                {
                    player.Dispose();
                    stream.Dispose();
                    if (!(error is IOException || error is TimeoutException || error is InvalidOperationException)) throw;
                    return;
                }
                if (typingPlayers.Count == 0) Closed += delegate
                {
                    foreach (SoundPlayer sample in typingPlayers.Values)
                    {
                        Stream data = sample.Stream;
                        sample.Dispose();
                        data.Dispose();
                    }
                };
                typingPlayers.Add(name, player);
            }
            try { player.Play(); lastTypingPlayer = player; }
            catch (InvalidOperationException) { }
        }

        private FrameworkElement BuildTypingEffectsSettings()
        {
            var content = Stack();
            content.Children.Add(ArcadeCardHeader("Оформление и эффекты", "moon", ReferenceAccent));
            var options = Stack();
            studioThemeCheck = SettingsSwitch("Светлая тема", LivePalette.IsLight);
            AutomationProperties.SetAutomationId(studioThemeCheck, "StudioLightTheme");
            RoutedEventHandler themeChanged = delegate
            {
                if ((studioThemeCheck.IsChecked == true) == LivePalette.IsLight) return;
                ToggleStudioTheme();
                studioThemeCheck.IsChecked = LivePalette.IsLight;
            };
            studioThemeCheck.Checked += themeChanged;
            studioThemeCheck.Unchecked += themeChanged;
            options.Children.Add(studioThemeCheck);

            Func<string, string, bool, string, CheckBox> option = (text, id, enabled, setting) =>
            {
                var check = SettingsSwitch(text, enabled);
                AutomationProperties.SetAutomationId(check, id);
                bool restoring = false;
                RoutedEventHandler change = delegate
                {
                    if (restoring) return;
                    var updated = Request("settings", setting, check.IsChecked == true);
                    if (updated.Exists && string.IsNullOrWhiteSpace(engine.Notice)) library = updated;
                    restoring = true;
                    check.IsChecked = library.B(setting, enabled);
                    restoring = false;
                    if (setting == "typingSounds" && !TypingSoundsEnabled && lastTypingPlayer != null)
                        lastTypingPlayer.Stop();
                };
                check.Checked += change;
                check.Unchecked += change;
                return check;
            };
            options.Children.Add(option("Искры при наборе", "TypingEffectsVisual", TypingVisualEffectsEnabled, "typingVisualEffects"));
            options.Children.Add(option("Звук", "TypingEffectsSound", TypingSoundsEnabled, "typingSounds"));
            var preview = Stack();

            var status = ReferenceLabel("Предпросмотр", 17, ReferenceText, true);
            status.HorizontalAlignment = HorizontalAlignment.Center;
            status.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(status, "TypingEffectsPreview");
            AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
            var stage = new Grid { Height = 74, ClipToBounds = true };
            var pulse = new LiveArcadePulse();
            stage.Children.Add(pulse);
            stage.Children.Add(status);
            preview.Children.Add(new Border { Background = ReferenceField, BorderBrush = ReferenceEdge,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Child = stage });
            int done = 0, errors = 0;
            pulse.Refresh(done, errors, 0, false, false);

            var samples = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            Action<string, string, string, int> sampleButton = (text, id, sound, advance) =>
            {
                var sample = ActionButton(text, delegate
                {
                    status.Text = text;
                    done += advance;
                    if (advance == 0) errors++;
                    pulse.Refresh(done, errors, advance == 12 ? 1 : 0, false, !TypingVisualEffectsEnabled);
                    if (TypingSoundsEnabled) PlayTypingSound(sound);
                });
                AutomationProperties.SetAutomationId(sample, "TypingEffectsPreview" + id);
                samples.Children.Add(sample);
            };
            sampleButton("Нажатие", "Hit", "blip", 1);
            sampleButton("Ошибка", "Miss", "boom", 0);
            sampleButton("Завершение", "Finish", "fireworks", 12);
            preview.Children.Add(samples);
            var columns = ResponsiveColumns(options, preview, 620, 0);
            columns.Margin = new Thickness(0, 9, 0, 0);
            content.Children.Add(columns);
            var panel = ArcadeCardPanel(content);
            panel.Margin = new Thickness(0, 12, 0, 0);
            return panel;
        }
    }
}
