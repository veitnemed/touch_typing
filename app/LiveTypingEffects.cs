using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace TouchTypingStudio
{
    internal sealed partial class LiveStudio
    {
        private readonly Dictionary<string, Queue<MediaPlayer>> voices = new Dictionary<string, Queue<MediaPlayer>>();
        private int typingFeedbackDone, typingFeedbackErrors;
        private bool hasTypingFeedback;
        private long previousBlip;

        private bool TypingVisualEffectsEnabled { get { return library.B("typingVisualEffects", true); } }
        private bool TypingSideAnimationEnabled { get { return library.B("typingSideAnimation", true); } }
        private bool TypingSceneMotionEnabled { get { return TypingVisualEffectsEnabled && TypingSideAnimationEnabled; } }
        private bool TypingSoundsEnabled { get { return library.B("typingSounds"); } }

        private Button BuildPauseAnimationControl()
        {
            const string label = "Анимация по краям";
            Button control = null;
            Action update = delegate
            {
                string text = TypingSideAnimationEnabled ? "включена" : "выключена";
                control.Content = ReferenceLabel(label + " " + text, 14, ReferenceText, false);
                AutomationProperties.SetItemStatus(control, text);
            };
            control = PauseAction(label, delegate
            {
                var updated = Request("settings", "typingSideAnimation", !TypingSideAnimationEnabled);
                if (updated.Exists && string.IsNullOrWhiteSpace(engine.Notice)) library = updated;
                if (!TypingSceneMotionEnabled) wallpaper.SetMotion(false);
                update();
            }, "PracticeSideAnimation", quiet: true);
            update();
            return control;
        }

        private void ProtectTypingRibbon()
        {
            FrameworkElement input = (FrameworkElement)codeTape ?? tape;
            if (practiceAlarm == null || input == null || !input.IsVisible || input.ActualWidth <= 0 || input.ActualHeight <= 0) return;
            try
            {
                var rectangle = input.TransformToVisual(practiceAlarm).TransformBounds(new Rect(input.RenderSize));
                rectangle.Inflate(10, 10);
                practiceAlarm.ProtectRibbon(rectangle);
            }
            catch (InvalidOperationException) { }
        }

        private void ResetTypingEffectAudio()
        {
            hasTypingFeedback = false;
            previousBlip = 0;
            if (TypingSoundsEnabled) PrepareHitSounds();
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
            else if (hit) PlayTypingSound("blip");
        }

        private void CompleteTypingEffectAudio()
        {
            if (TypingSoundsEnabled) PlayTypingSound("fireworks");
        }

        private void PrepareHitSounds()
        {
            SoundVoices("blip");
            SoundVoices("blip-bright");
        }

        private Queue<MediaPlayer> SoundVoices(string name)
        {
            Queue<MediaPlayer> pool;
            if (!voices.TryGetValue(name, out pool))
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sound", name + ".wav");
                if (!File.Exists(path)) return null;
                var source = new Uri(path, UriKind.Absolute);
                pool = new Queue<MediaPlayer>();
                int count = name == "fireworks" ? 2 : 4;
                for (int i = 0; i < count; i++)
                {
                    var voice = new MediaPlayer { Volume = name == "boom" ? .46 : .62 };
                    voice.Open(source);
                    pool.Enqueue(voice);
                }
                voices.Add(name, pool);
            }
            return pool;
        }

        private void PlayTypingSound(string name)
        {
            if (name == "blip")
            {
                long now = Stopwatch.GetTimestamp();
                if (previousBlip != 0 && now - previousBlip < Stopwatch.Frequency * .16) name = "blip-bright";
                previousBlip = now;
            }
            else previousBlip = 0;
            var pool = SoundVoices(name);
            if (pool == null) return;
            // Each sample has independent voices. A mistake or a fanfare can decay
            // naturally while the next letter starts on a different voice.
            var player = pool.Dequeue();
            pool.Enqueue(player);
            player.Position = TimeSpan.Zero;
            player.Play();
        }

        private void SilenceEffects()
        {
            foreach (var pool in voices.Values)
                foreach (var player in pool) player.Stop();
        }

        private FrameworkElement BuildTypingEffectsSettings()
        {
            var content = Stack();
            content.Children.Add(ArcadeCardHeader("Оформление и эффекты", "moon", ReferenceAccent));
            var options = Stack();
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
                    if (setting == "typingSounds")
                    {
                        if (TypingSoundsEnabled) PrepareHitSounds();
                        else SilenceEffects();
                    }
                };
                check.Checked += change;
                check.Unchecked += change;
                return check;
            };
            options.Children.Add(option("Эффекты в занятиях", "TypingEffectsVisual", TypingVisualEffectsEnabled, "typingVisualEffects"));
            options.Children.Add(option("Анимация по краям", "TypingEffectsSideAnimation", TypingSideAnimationEnabled, "typingSideAnimation"));
            options.Children.Add(option("Краска", "TypingEffectsPaint", library.B("typingPaint"), "typingPaint"));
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
