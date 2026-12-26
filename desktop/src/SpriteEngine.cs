using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DesktopBot
{
    public struct SpriteRect
    {
        public int X;
        public int Y;
        public int Width;
        public int Height;

        public SpriteRect(int x, int y, int width, int height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }
    }

    internal struct MicroStep
    {
        public string Animation;
        public int FrameIndex;
        public int DurationMs;

        public MicroStep(string animation, int frameIndex, int durationMs)
        {
            Animation = animation;
            FrameIndex = frameIndex;
            DurationMs = durationMs;
        }
    }

    public sealed class SpriteEngine : IDisposable
    {
        private readonly SpriteManifest _manifest;
        private readonly string _sheetFullPath;
        private readonly Dictionary<string, BitmapSource[]> _framesByAnim;
        private readonly DispatcherTimer _timer;
        private readonly Random _rng;
        private readonly Queue<MicroStep> _organicQueue;

        private string _currentAnimation;
        private int _currentSequenceIndex;
        private bool _loopCurrent;
        private string _fallbackAnimation;
        private bool _organicIdleMode;
        private int _lastBehaviorKind;
        private bool _visemeActive;
        private bool _speechIntroHold;

        public event Action<BitmapSource> FrameChanged;
        public event Action<string> OneShotCompleted;

        public SpriteManifest Manifest { get { return _manifest; } }
        public string CurrentAnimation { get { return _currentAnimation; } }

        public ICollection<string> AnimationNames
        {
            get { return _manifest.animations.Keys; }
        }

        public SpriteEngine(SpriteManifest manifest, string baseDirectory)
        {
            if (manifest == null) throw new ArgumentNullException("manifest");
            _manifest = manifest;
            _sheetFullPath = Path.IsPathRooted(manifest.sheetPath)
                ? manifest.sheetPath
                : Path.Combine(baseDirectory, manifest.sheetPath);

            if (!File.Exists(_sheetFullPath))
            {
                throw new FileNotFoundException("Sprite sheet image not found.", _sheetFullPath);
            }

            _framesByAnim = new Dictionary<string, BitmapSource[]>(StringComparer.OrdinalIgnoreCase);
            _rng = new Random();
            _organicQueue = new Queue<MicroStep>();
            LoadAndSliceFrames();

            _timer = new DispatcherTimer(DispatcherPriority.Render);
            _timer.Tick += OnTimerTick;
            _currentAnimation = ResolveBestAvailable("idle");
            _fallbackAnimation = _currentAnimation;
        }

        public static int[] GetEffectiveSequence(AnimationDef anim)
        {
            if (anim == null) return new int[] { 0 };
            if (anim.frameSequence != null && anim.frameSequence.Length > 0)
            {
                return anim.frameSequence;
            }
            int count = anim.frames > 0 ? anim.frames : 1;
            int[] seq = new int[count];
            for (int i = 0; i < count; i++)
            {
                seq[i] = i;
            }
            return seq;
        }

        public static SpriteRect ComputeFrameRect(SpriteManifest manifest, AnimationDef anim, int sequenceIndex)
        {
            int[] seq = GetEffectiveSequence(anim);
            int safeIdx = ((sequenceIndex % seq.Length) + seq.Length) % seq.Length;
            int col = seq[safeIdx];
            if (col < 0) col = 0;
            if (col >= manifest.columns) col = manifest.columns - 1;

            int row = anim.row;
            if (row < 0) row = 0;
            if (row >= manifest.rows) row = manifest.rows - 1;

            return new SpriteRect(
                col * manifest.cellWidth,
                row * manifest.cellHeight,
                manifest.cellWidth,
                manifest.cellHeight);
        }

        public static int MapVisemeToMouthFrame(int visemeId)
        {
            // Row 3 has 4 frames: 0=small/closed 'o', 1=wide open 'O'+sparkle, 2=mid 'O', 3=tall 'O'
            if (visemeId == 0) return 0;
            switch (visemeId)
            {
                case 1:
                case 2:
                case 3:
                case 9:
                case 10:
                case 11:
                    return 1;
                case 4:
                case 5:
                case 8:
                case 12:
                    return 3;
                case 6:
                case 7:
                case 14:
                case 15:
                case 16:
                case 17:
                case 18:
                case 19:
                case 20:
                case 21:
                    return 2;
                default:
                    return 0;
            }
        }

        private void LoadAndSliceFrames()
        {
            BitmapImage sheet = new BitmapImage();
            sheet.BeginInit();
            sheet.UriSource = new Uri(_sheetFullPath, UriKind.Absolute);
            sheet.CacheOption = BitmapCacheOption.OnLoad;
            sheet.EndInit();
            sheet.Freeze();

            foreach (KeyValuePair<string, AnimationDef> kv in _manifest.animations)
            {
                AnimationDef anim = kv.Value;
                int[] seq = GetEffectiveSequence(anim);
                BitmapSource[] frames = new BitmapSource[seq.Length];

                for (int i = 0; i < seq.Length; i++)
                {
                    SpriteRect rect = ComputeFrameRect(_manifest, anim, i);
                    int maxX = Math.Min(rect.X + rect.Width, sheet.PixelWidth);
                    int maxY = Math.Min(rect.Y + rect.Height, sheet.PixelHeight);
                    int w = Math.Max(1, maxX - rect.X);
                    int h = Math.Max(1, maxY - rect.Y);

                    CroppedBitmap cropped = new CroppedBitmap(sheet, new Int32Rect(rect.X, rect.Y, w, h));
                    cropped.Freeze();
                    frames[i] = cropped;
                }

                _framesByAnim[kv.Key] = frames;
            }
        }

        public void Start()
        {
            StartOrganicIdle();
        }

        public void Pause()
        {
            _timer.Stop();
        }

        public void Resume()
        {
            if (!_timer.IsEnabled)
            {
                _timer.Start();
            }
        }

        public string ResolveBestAvailable(string requested)
        {
            if (!string.IsNullOrEmpty(requested) && _framesByAnim.ContainsKey(requested))
            {
                return requested;
            }
            if (_framesByAnim.ContainsKey("idle")) return "idle";
            foreach (string key in _framesByAnim.Keys)
            {
                return key;
            }
            return string.Empty;
        }

        public void StartOrganicIdle()
        {
            _organicIdleMode = true;
            _visemeActive = false;
            _speechIntroHold = false;
            _organicQueue.Clear();
            _currentAnimation = ResolveBestAvailable("idle");
            _currentSequenceIndex = 0;
            _loopCurrent = true;
            _fallbackAnimation = _currentAnimation;

            EmitSpecificFrame(_currentAnimation, 0);
            _timer.Interval = TimeSpan.FromMilliseconds(_rng.Next(1600, 4400));
            if (!_timer.IsEnabled) _timer.Start();
        }

        public void Play(string animationName, bool? overrideLoop = null, string fallbackAnimation = "idle")
        {
            if (string.Equals(animationName, "idle", StringComparison.OrdinalIgnoreCase) &&
                (!overrideLoop.HasValue || overrideLoop.Value))
            {
                StartOrganicIdle();
                return;
            }

            _organicIdleMode = false;
            _visemeActive = false;
            _speechIntroHold = false;
            _organicQueue.Clear();

            string resolved = ResolveBestAvailable(animationName);
            if (string.IsNullOrEmpty(resolved)) return;

            AnimationDef def = _manifest.animations[resolved];
            _currentAnimation = resolved;
            _currentSequenceIndex = 0;
            _loopCurrent = overrideLoop.HasValue ? overrideLoop.Value : def.loop;
            _fallbackAnimation = ResolveBestAvailable(fallbackAnimation);

            double fps = def.fps > 0 ? def.fps : 6.0;
            _timer.Interval = TimeSpan.FromMilliseconds(1000.0 / fps);
            EmitCurrentFrame();
            if (!_timer.IsEnabled)
            {
                _timer.Start();
            }
        }

        public void BeginSpeechReaction(string expressionAnimation, bool hasAudio, bool expectVisemes)
        {
            _organicIdleMode = false;
            _organicQueue.Clear();
            _visemeActive = hasAudio && expectVisemes;

            string resolved = ResolveBestAvailable(expressionAnimation);
            bool isDistinctExpression = !string.IsNullOrEmpty(resolved) &&
                !string.Equals(resolved, "talking", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(resolved, "idle", StringComparison.OrdinalIgnoreCase);

            if (hasAudio && expectVisemes)
            {
                if (isDistinctExpression)
                {
                    // Show the expressive reaction briefly at the start of speech, then visemes take over mouth motion.
                    _speechIntroHold = true;
                    _currentAnimation = resolved;
                    _currentSequenceIndex = 0;
                    _loopCurrent = true;
                    _timer.Interval = TimeSpan.FromMilliseconds(160);
                    EmitCurrentFrame();
                    if (!_timer.IsEnabled) _timer.Start();

                    // After ~950ms, let visemes drive mouth movement seamlessly.
                    DispatcherTimer release = new DispatcherTimer();
                    release.Interval = TimeSpan.FromMilliseconds(950);
                    release.Tick += delegate
                    {
                        release.Stop();
                        _speechIntroHold = false;
                    };
                    release.Start();
                }
                else
                {
                    _speechIntroHold = false;
                    _currentAnimation = ResolveBestAvailable("talking");
                    _currentSequenceIndex = 0;
                    _timer.Stop();
                    EmitSpecificFrame(_currentAnimation, 0);
                }
            }
            else if (hasAudio && !expectVisemes)
            {
                // Cloud TTS audio (MP3): show distinct reaction briefly, then organic jittered talking mouth movement
                _speechIntroHold = false;
                if (isDistinctExpression)
                {
                    Play(resolved, true, "talking");
                    DispatcherTimer switchTalk = new DispatcherTimer();
                    switchTalk.Interval = TimeSpan.FromMilliseconds(950);
                    switchTalk.Tick += delegate
                    {
                        switchTalk.Stop();
                        if (!_organicIdleMode && !_visemeActive &&
                            string.Equals(_currentAnimation, resolved, StringComparison.OrdinalIgnoreCase))
                        {
                            Play("talking", true, "idle");
                        }
                    };
                    switchTalk.Start();
                }
                else
                {
                    Play("talking", true, "idle");
                }
            }
            else
            {
                // Muted speech: play reaction if distinct, otherwise jittered organic talking cadence
                Play(isDistinctExpression ? resolved : "talking", true, "idle");
            }
        }

        public void ApplySpeechViseme(int visemeId)
        {
            if (!_visemeActive || _speechIntroHold) return;
            string talkAnim = ResolveBestAvailable("talking");
            if (string.IsNullOrEmpty(talkAnim)) return;

            int frameIdx = MapVisemeToMouthFrame(visemeId);
            EmitSpecificFrame(talkAnim, frameIdx);
        }

        public void SetState(BotState state)
        {
            switch (state)
            {
                case BotState.Idle:
                    StartOrganicIdle();
                    break;
                case BotState.Listening:
                    Play("listening", true, "idle");
                    break;
                case BotState.Thinking:
                    Play("thinking", true, "idle");
                    break;
                case BotState.Talking:
                    Play("talking", true, "idle");
                    break;
            }
        }

        private void EnqueueRandomIdleBehavior()
        {
            // Avoid repeating the exact same behavior twice in a row.
            int pick;
            do
            {
                int roll = _rng.Next(100);
                if (roll < 38) pick = 0;       // Single blink
                else if (roll < 55) pick = 1;  // Double blink
                else if (roll < 75) pick = 2;  // Glance left and back
                else if (roll < 90) pick = 3;  // Quick curious side-eye
                else pick = 4;                 // Brief thoughtful look
            } while (pick == _lastBehaviorKind);
            _lastBehaviorKind = pick;

            if (pick == 0)
            {
                _organicQueue.Enqueue(new MicroStep("idle", 7, 130)); // frameSequence[7] is col 3 (blink)
                _organicQueue.Enqueue(new MicroStep("idle", 0, _rng.Next(1800, 4600)));
            }
            else if (pick == 1)
            {
                _organicQueue.Enqueue(new MicroStep("idle", 7, 110));
                _organicQueue.Enqueue(new MicroStep("idle", 0, 95));
                _organicQueue.Enqueue(new MicroStep("idle", 7, 120));
                _organicQueue.Enqueue(new MicroStep("idle", 0, _rng.Next(2000, 4800)));
            }
            else if (pick == 2)
            {
                _organicQueue.Enqueue(new MicroStep("idle", 2, _rng.Next(260, 420))); // col 1
                _organicQueue.Enqueue(new MicroStep("idle", 4, _rng.Next(260, 420))); // col 2
                _organicQueue.Enqueue(new MicroStep("idle", 0, _rng.Next(1700, 4200)));
            }
            else if (pick == 3)
            {
                _organicQueue.Enqueue(new MicroStep("idle", 4, _rng.Next(360, 600)));
                _organicQueue.Enqueue(new MicroStep("idle", 0, _rng.Next(1600, 3900)));
            }
            else
            {
                if (_framesByAnim.ContainsKey("thinking"))
                {
                    _organicQueue.Enqueue(new MicroStep("thinking", 0, 320));
                    _organicQueue.Enqueue(new MicroStep("thinking", 1, 420));
                    _organicQueue.Enqueue(new MicroStep("thinking", 2, 320));
                }
                _organicQueue.Enqueue(new MicroStep("idle", 0, _rng.Next(2200, 4600)));
            }
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            if (_organicIdleMode)
            {
                if (_organicQueue.Count == 0)
                {
                    EnqueueRandomIdleBehavior();
                }

                MicroStep step = _organicQueue.Dequeue();
                EmitSpecificFrame(step.Animation, step.FrameIndex);
                _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(60, step.DurationMs));
                return;
            }

            BitmapSource[] frames;
            if (!_framesByAnim.TryGetValue(_currentAnimation, out frames) || frames.Length == 0)
            {
                return;
            }

            // Slight natural cadence jitter during non-viseme talking
            if (string.Equals(_currentAnimation, "talking", StringComparison.OrdinalIgnoreCase) && !_visemeActive)
            {
                int nextIdx = (_rng.Next(100) < 18) ? 0 : _rng.Next(frames.Length);
                _currentSequenceIndex = nextIdx;
                EmitCurrentFrame();
                int pauseMs = (nextIdx == 0 && _rng.Next(100) < 35) ? _rng.Next(160, 260) : _rng.Next(95, 165);
                _timer.Interval = TimeSpan.FromMilliseconds(pauseMs);
                return;
            }

            if (_currentSequenceIndex + 1 < frames.Length)
            {
                _currentSequenceIndex++;
                EmitCurrentFrame();
            }
            else if (_loopCurrent)
            {
                _currentSequenceIndex = 0;
                EmitCurrentFrame();
            }
            else
            {
                string finished = _currentAnimation;
                if (OneShotCompleted != null)
                {
                    OneShotCompleted(finished);
                }
                Play(_fallbackAnimation, true, _fallbackAnimation);
            }
        }

        private void EmitCurrentFrame()
        {
            EmitSpecificFrame(_currentAnimation, _currentSequenceIndex);
        }

        private void EmitSpecificFrame(string animName, int index)
        {
            BitmapSource[] frames;
            if (_framesByAnim.TryGetValue(animName, out frames) && frames.Length > 0)
            {
                int safeIdx = ((index % frames.Length) + frames.Length) % frames.Length;
                if (FrameChanged != null)
                {
                    FrameChanged(frames[safeIdx]);
                }
            }
        }

        public Icon CreateTrayIcon(int iconSize = 32)
        {
            try
            {
                string iconAnim = ResolveBestAvailable("idle");
                AnimationDef def = _manifest.animations[iconAnim];
                SpriteRect rect = ComputeFrameRect(_manifest, def, 0);

                using (Bitmap full = new Bitmap(_sheetFullPath))
                using (Bitmap cropped = new Bitmap(iconSize, iconSize))
                using (Graphics g = Graphics.FromImage(cropped))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.Clear(Color.Transparent);
                    g.DrawImage(
                        full,
                        new Rectangle(0, 0, iconSize, iconSize),
                        new Rectangle(rect.X, rect.Y, rect.Width, rect.Height),
                        GraphicsUnit.Pixel);

                    IntPtr hIcon = cropped.GetHicon();
                    try
                    {
                        Icon cloned = (Icon)Icon.FromHandle(hIcon).Clone();
                        return cloned;
                    }
                    finally
                    {
                        DestroyIcon(hIcon);
                    }
                }
            }
            catch
            {
                return SystemIcons.Application;
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public void Dispose()
        {
            _timer.Stop();
            _timer.Tick -= OnTimerTick;
        }
    }
}
