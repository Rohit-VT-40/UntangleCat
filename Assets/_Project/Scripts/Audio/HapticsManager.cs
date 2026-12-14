using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UntangleCat.Core;
using UntangleCat.Data;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace UntangleCat.Audio
{
    /// <summary>
    /// Cross-platform tactile haptics engine for UntangleCat.
    /// Uses native Android VibrationEffect waveforms (API 26+ with amplitude-control awareness),
    /// iOS UIKit Taptic Engine generators, and optional Gamepad dual-motor rumble.
    /// </summary>
    public class HapticsManager : MonoBehaviour
    {
        public static HapticsManager Instance { get; private set; }

        private Coroutine _rumbleCoroutine;
        private float _lastTapTime = -10f;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void _Untangle_ImpactHaptic(int style);
        [DllImport("__Internal")] private static extern void _Untangle_SelectionHaptic();
        [DllImport("__Internal")] private static extern void _Untangle_NotificationHaptic(int type);
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidJavaObject _vibrator;
        private static AndroidJavaClass _vibrationEffectClass;
        private static int _sdkInt = -1;
        private static bool _hasAmplitudeControl;
        private static bool _androidInitialized;
        private static bool _androidFallbackRequired;
#endif

        public void Initialize()
        {
            Instance = this;
#if UNITY_ANDROID && !UNITY_EDITOR
            EnsureAndroidVibrator();
#endif
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                return;
            }
            Instance = this;
        }

        private void OnDisable()
        {
            StopGamepadRumbleImmediate();
        }

        private void OnDestroy()
        {
            StopGamepadRumbleImmediate();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private static bool CanPlay => ProgressService.HapticsEnabled && (GameSettings.Active == null || GameSettings.Active.enableHaptics);

        public void PlayTap()
        {
            if (!CanPlay) return;
            if (Time.unscaledTime - _lastTapTime < 0.04f) return;
            _lastTapTime = Time.unscaledTime;

#if UNITY_IOS && !UNITY_EDITOR
            _Untangle_SelectionHaptic();
#elif UNITY_ANDROID && !UNITY_EDITOR
            PlayAndroidOneShot(12, 78);
#endif
            TriggerGamepadRumble(0.05f, 0.24f, 0.024f);
        }

        public void PlayUiClick()
        {
            if (!CanPlay) return;

#if UNITY_IOS && !UNITY_EDITOR
            _Untangle_ImpactHaptic(0);
#elif UNITY_ANDROID && !UNITY_EDITOR
            PlayAndroidOneShot(10, 65);
#endif
            TriggerGamepadRumble(0.04f, 0.18f, 0.020f);
        }

        public void PlayUndo()
        {
            if (!CanPlay) return;

#if UNITY_IOS && !UNITY_EDITOR
            _Untangle_ImpactHaptic(0);
#elif UNITY_ANDROID && !UNITY_EDITOR
            PlayAndroidOneShot(16, 100);
#endif
            TriggerGamepadRumble(0.14f, 0.22f, 0.032f);
        }

        public void PlayMergeKiss()
        {
            if (!CanPlay) return;

#if UNITY_IOS && !UNITY_EDITOR
            _Untangle_ImpactHaptic(3);
#elif UNITY_ANDROID && !UNITY_EDITOR
            PlayAndroidOneShot(14, 110);
#endif
            TriggerGamepadRumble(0.10f, 0.30f, 0.030f);
        }

        public void PlayConnectClear()
        {
            if (!CanPlay) return;

#if UNITY_IOS && !UNITY_EDITOR
            _Untangle_ImpactHaptic(1);
#elif UNITY_ANDROID && !UNITY_EDITOR
            PlayAndroidWaveform(new long[] { 0, 16, 32, 28 }, new int[] { 0, 120, 0, 210 });
#endif
            TriggerGamepadRumble(0.32f, 0.65f, 0.075f);
        }

        public void PlayBlockedBonk()
        {
            if (!CanPlay) return;

#if UNITY_IOS && !UNITY_EDITOR
            _Untangle_NotificationHaptic(2);
#elif UNITY_ANDROID && !UNITY_EDITOR
            PlayAndroidWaveform(new long[] { 0, 40, 38, 24 }, new int[] { 0, 250, 0, 150 });
#endif
            TriggerGamepadRumble(0.85f, 0.55f, 0.12f);
        }

        public void PlayStarPop(int starIndex)
        {
            if (!CanPlay) return;

#if UNITY_IOS && !UNITY_EDITOR
            _Untangle_ImpactHaptic(Mathf.Clamp(starIndex, 0, 2));
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (starIndex <= 0) PlayAndroidOneShot(16, 120);
            else if (starIndex == 1) PlayAndroidOneShot(24, 175);
            else PlayAndroidOneShot(34, 235);
#endif
            float low = Mathf.Lerp(0.16f, 0.45f, Mathf.Clamp01(starIndex / 2f));
            float high = Mathf.Lerp(0.28f, 0.70f, Mathf.Clamp01(starIndex / 2f));
            TriggerGamepadRumble(low, high, 0.055f);
        }

        public void PlayStageWin()
        {
            if (!CanPlay) return;

#if UNITY_IOS && !UNITY_EDITOR
            _Untangle_NotificationHaptic(0);
#elif UNITY_ANDROID && !UNITY_EDITOR
            PlayAndroidWaveform(new long[] { 0, 22, 55, 28, 55, 44 }, new int[] { 0, 130, 0, 185, 0, 250 });
#endif
            TriggerGamepadRumble(0.50f, 0.80f, 0.18f);
        }

        public void PlayOutOfLives()
        {
            if (!CanPlay) return;

#if UNITY_IOS && !UNITY_EDITOR
            _Untangle_NotificationHaptic(2);
#elif UNITY_ANDROID && !UNITY_EDITOR
            PlayAndroidWaveform(new long[] { 0, 55, 55, 75 }, new int[] { 0, 220, 0, 155 });
#endif
            TriggerGamepadRumble(0.75f, 0.25f, 0.20f);
        }

        private void TriggerGamepadRumble(float lowFreq, float highFreq, float duration)
        {
            Gamepad pad = Gamepad.current;
            if (pad == null) return;

            if (_rumbleCoroutine != null)
            {
                StopCoroutine(_rumbleCoroutine);
            }
            _rumbleCoroutine = StartCoroutine(GamepadRumbleRoutine(pad, lowFreq, highFreq, duration));
        }

        private IEnumerator GamepadRumbleRoutine(Gamepad pad, float lowFreq, float highFreq, float duration)
        {
            pad.SetMotorSpeeds(lowFreq, highFreq);
            yield return new WaitForSecondsRealtime(duration);
            if (Gamepad.current == pad)
            {
                pad.SetMotorSpeeds(0f, 0f);
            }
            _rumbleCoroutine = null;
        }

        private static void StopGamepadRumbleImmediate()
        {
            if (Gamepad.current != null)
            {
                Gamepad.current.SetMotorSpeeds(0f, 0f);
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static void EnsureAndroidVibrator()
        {
            if (_androidInitialized) return;
            _androidInitialized = true;

            try
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                {
                    _sdkInt = version.GetStatic<int>("SDK_INT");
                }

                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var currentActivity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (currentActivity == null)
                    {
                        _androidFallbackRequired = true;
                        return;
                    }

                    if (_sdkInt >= 31)
                    {
                        using (var vm = currentActivity.Call<AndroidJavaObject>("getSystemService", "vibrator_manager"))
                        {
                            if (vm != null)
                            {
                                _vibrator = vm.Call<AndroidJavaObject>("getDefaultVibrator");
                            }
                        }
                    }

                    if (_vibrator == null)
                    {
                        _vibrator = currentActivity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    }

                    if (_vibrator == null)
                    {
                        _androidFallbackRequired = true;
                        return;
                    }

                    bool hasVib = _vibrator.Call<bool>("hasVibrator");
                    if (!hasVib)
                    {
                        _vibrator.Dispose();
                        _vibrator = null;
                        return;
                    }

                    if (_sdkInt >= 26)
                    {
                        _vibrationEffectClass = new AndroidJavaClass("android.os.VibrationEffect");
                        _hasAmplitudeControl = _vibrator.Call<bool>("hasAmplitudeControl");
                    }
                }
            }
            catch
            {
                _vibrator = null;
                _androidFallbackRequired = true;
            }
        }

        private static void PlayAndroidOneShot(long milliseconds, int amplitude)
        {
            EnsureAndroidVibrator();
            if (_vibrator == null)
            {
                if (_androidFallbackRequired && milliseconds >= 28)
                {
                    Handheld.Vibrate();
                }
                return;
            }

            try
            {
                if (_sdkInt >= 26 && _vibrationEffectClass != null)
                {
                    int amp = _hasAmplitudeControl ? Mathf.Clamp(amplitude, 1, 255) : -1;
                    using (var effect = _vibrationEffectClass.CallStatic<AndroidJavaObject>("createOneShot", milliseconds, amp))
                    {
                        _vibrator.Call("vibrate", effect);
                    }
                }
                else
                {
                    _vibrator.Call("vibrate", milliseconds);
                }
            }
            catch
            {
                // Keep gameplay uninterrupted on OEM vibrator quirks
            }
        }

        private static void PlayAndroidWaveform(long[] timings, int[] amplitudes)
        {
            EnsureAndroidVibrator();
            if (_vibrator == null)
            {
                if (_androidFallbackRequired)
                {
                    Handheld.Vibrate();
                }
                return;
            }

            try
            {
                if (_sdkInt >= 26 && _vibrationEffectClass != null)
                {
                    using (var effect = _hasAmplitudeControl
                        ? _vibrationEffectClass.CallStatic<AndroidJavaObject>("createWaveform", timings, amplitudes, -1)
                        : _vibrationEffectClass.CallStatic<AndroidJavaObject>("createWaveform", timings, -1))
                    {
                        _vibrator.Call("vibrate", effect);
                    }
                }
                else
                {
                    _vibrator.Call("vibrate", timings, -1);
                }
            }
            catch
            {
                // Keep gameplay uninterrupted on OEM vibrator quirks
            }
        }
#endif
    }
}
