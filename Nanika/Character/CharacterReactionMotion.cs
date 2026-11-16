using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Nanika.Character
{
    internal readonly record struct ReactionMotion(double Angle, double X, double Y, double Seconds);

    // A dedicated render layer keeps gestures separate from breathing, blinking and window position.
    internal sealed class CharacterReactionMotion
    {
        private readonly RotateTransform rotation = new();
        private readonly TranslateTransform translation = new();

        public CharacterReactionMotion(FrameworkElement layer)
        {
            var group = new TransformGroup();
            group.Children.Add(rotation);
            group.Children.Add(translation);
            layer.RenderTransformOrigin = new Point(0.5, 0.8);
            layer.RenderTransform = group;
        }

        internal static ReactionMotion? Select(string? reactionKey)
        {
            string[] parts = reactionKey?.Split('.') ?? Array.Empty<string>();
            if (parts.Length != 4 || parts[0] != "reaction" ||
                parts[2] is not ("Reserved" or "Warm" or "Close")) return null;
            double strength = parts[1] switch
            {
                "AfterCare" => 0.35,
                "HeadBoundary" or "BodyCombo" => 0.45,
                "AfterAppreciation" or "Reunion" => 1.0,
                "HeadFirst" or "HeadAgain" or "BodyFirst" or "BodyAgain" or
                    "RespectPause" or "AfterPat" or "AfterPlay" => 0.65,
                _ => 0
            };
            if (strength == 0) return null;
            ReactionMotion? profile = parts[3] switch
            {
                "tsundere" => new(-3, -4, 0, 0.85),
                "neutral" => new(0.6, 0, 4, 0.95),
                "littleSister" => new(2, 1, -7, 0.70),
                "roliBaba" => new(2.5, 2, -1, 1.15),
                _ => null
            };
            return profile is { } p ? new(p.Angle * strength, p.X * strength, p.Y * strength,
                parts[1] == "AfterCare" ? 1.2 : p.Seconds) : null;
        }

        internal static DoubleAnimationUsingKeyFrames CreateAnimation(double peak, double seconds)
        {
            var animation = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromSeconds(seconds),
                FillBehavior = FillBehavior.Stop
            };
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(peak,
                KeyTime.FromTimeSpan(TimeSpan.FromSeconds(seconds * 0.35)), new KeySpline(0.2, 0, 0.3, 1)));
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(0,
                KeyTime.FromTimeSpan(TimeSpan.FromSeconds(seconds)), new KeySpline(0.4, 0, 0.6, 1)));
            return animation;
        }

        public void Play(string? reactionKey, bool enabled)
        {
            Stop();
            if (!enabled || Select(reactionKey) is not { } motion) return;
            rotation.BeginAnimation(RotateTransform.AngleProperty, CreateAnimation(motion.Angle, motion.Seconds));
            translation.BeginAnimation(TranslateTransform.XProperty, CreateAnimation(motion.X, motion.Seconds));
            translation.BeginAnimation(TranslateTransform.YProperty, CreateAnimation(motion.Y, motion.Seconds));
        }

        public void Stop()
        {
            rotation.BeginAnimation(RotateTransform.AngleProperty, null);
            translation.BeginAnimation(TranslateTransform.XProperty, null);
            translation.BeginAnimation(TranslateTransform.YProperty, null);
        }
    }
}
