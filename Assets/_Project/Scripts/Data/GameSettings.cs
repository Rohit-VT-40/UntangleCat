using System.Collections.Generic;
using UnityEngine;
using UntangleCat.Core;
using UntangleCat.Visuals;

namespace UntangleCat.Data
{
    /// <summary>
    /// Centralized ScriptableObject configuration for performance, gameplay rules,
    /// camera/board controls, yarn & cat color palettes, UI/tabletop colors, and audio/haptics.
    /// Editable directly in the Unity Inspector.
    /// </summary>
    [CreateAssetMenu(fileName = "GameSettings", menuName = "UntangleCat/Game Settings")]
    public class GameSettings : ScriptableObject
    {
        public static GameSettings Active { get; private set; }

        [Header("Level Database")]
        public LevelDatabase activeLevelDatabase;

        [Header("Performance & Display")]
        [Range(30, 120)] public int targetFrameRate = 60;
        [Range(0, 2)] public int vSyncCount = 0;
        public ScreenOrientation screenOrientation = ScreenOrientation.Portrait;

        [Header("Gameplay & Scoring")]
        [Min(1)] public int defaultMaxLives = 3;
        [Min(0)] public int threeStarMaxMistakes = 0;
        [Min(0)] public int twoStarMaxMistakes = 1;
        [Min(0f)] public float stageWinModalDelay = 0.45f;
        [Min(0f)] public float outOfLivesModalDelay = 0.32f;
        public string blockedToastMessage = "Bonk! Another kitty is sitting on that yarn!";

        [Header("Board & Camera Controls")]
        public bool fitBoardToScreen;
        [Min(0.1f)] public float tapHitRadius = 0.48f;
        [Min(0.05f)] public float slideDuration = 0.46f;
        [Range(0.5f, 2.0f)] public float defaultZoom = 1.0f;
        [Range(1.0f, 4.0f)] public float maxZoom = 2.4f;
        [Range(1.0f, 3.0f)] public float doubleTapZoom = 1.85f;

        [Header("Yarn Visuals")]
        public YarnRenderStyle yarnRenderStyle = YarnRenderStyle.Stitched;
        [Range(0.04f, 0.20f)] public float yarnHalfWidth = 0.098f;
        [Range(0.05f, 0.40f)] public float yarnShadowWidth = 0.195f;
        public Vector2 yarnShadowOffset = new Vector2(0.04f, -0.06f);
        public Color yarnShadowColor = new Color(0.22f, 0.14f, 0.09f, 0.12f);
        [Range(1f, 8f)] public float stitchedDashFrequency = 3.6f;
        [Range(1f, 8f)] public float twistedFrequency = 3.1f;

        [Header("Yarn & Cat Color Palettes")]
        public List<YarnColorPalette.PaletteEntry> yarnPalettes = new List<YarnColorPalette.PaletteEntry>();

        [Header("Cat Node Visuals")]
        [Range(0.4f, 1.4f)] public float catBaseScale = 0.78f;
        public Color catHeadBaseColor = new Color(1.0f, 0.992f, 0.976f, 1f);
        public Color catShadowColor = new Color(0.22f, 0.14f, 0.08f, 0.16f);
        public Color hintHaloColor = new Color(1f, 0.58f, 0.08f, 0.95f);
        public Color hoverHaloColor = new Color(1f, 0.72f, 0.14f, 0.82f);
        public Color blockerPulseColor = new Color(0.96f, 0.25f, 0.34f, 0.95f);

        [Header("Tabletop & HUD Colors")]
        [Range(0.8f, 4.0f)] public float woodTilesPerScreenHeight = 1.60f;
        public Vector2 matPadding = new Vector2(1.65f, 1.65f);
        public Color matPawTint = new Color(0.80f, 0.67f, 0.55f, 0.44f);
        public Color starGoldColor = new Color(1.0f, 0.74f, 0.10f, 1f);
        public Color starEmptyColor = new Color(0.84f, 0.81f, 0.78f, 1f);
        public Color heartActiveColor = Color.white;
        public Color heartEmptyColor = new Color(0.52f, 0.48f, 0.46f, 0.45f);

        [Header("Audio & Haptics")]
        public bool enableHaptics = true;
        [Range(0f, 1f)] public float masterSfxVolume = 1.0f;
        [Range(0f, 1f)] public float clearSfxVolume = 0.72f;
        [Range(0f, 1f)] public float blockedSfxVolume = 0.55f;
        [Range(0f, 1f)] public float clickSfxVolume = 0.45f;
        [Range(0f, 1f)] public float winSfxVolume = 0.75f;
        [Range(0f, 1f)] public float starSfxVolume = 0.58f;
        [Range(0f, 1f)] public float failSfxVolume = 0.60f;

        [Header("Shaders & Tabletop")]
        public TabletopSpriteSet tabletopSprites;
        public Shader stitchedYarnShader;
        public Shader twistedYarnShader;
        public Shader spriteUnlitShader;
        public Texture2D yarnFallbackTexture;

        [Header("Gameplay Sprites")]
        public Sprite catBase;
        public Sprite catOutlineRing;
        public Sprite catFaceOverlay;
        public Sprite catEyesOpen;
        public Sprite catEyesBlink;
        public Sprite catEyesHappy;
        public Sprite catEyesDizzy;
        public Sprite[] catMarkings = new Sprite[4];
        public Sprite softShadow;
        public Sprite haloRing;
        public Sprite starFilled;
        public Sprite heartFilled;
        public Sprite sparkle;

        public static bool SoundEnabled
        {
            get => ProgressService.SoundEnabled;
            set => ProgressService.SoundEnabled = value;
        }

        public static bool HapticsEnabled
        {
            get => ProgressService.HapticsEnabled;
            set => ProgressService.HapticsEnabled = value;
        }

        private void Reset()
        {
            ResetYarnPalettesToDefaults();
        }

        private void OnEnable()
        {
            if (yarnPalettes == null || yarnPalettes.Count == 0)
            {
                ResetYarnPalettesToDefaults();
            }
        }

        [ContextMenu("Reset Yarn Palettes To Defaults")]
        public void ResetYarnPalettesToDefaults()
        {
            yarnPalettes = YarnColorPalette.CreateDefaultList();
        }

        public void ApplyPlatformSettings()
        {
            Active = this;
            QualitySettings.vSyncCount = vSyncCount;
            Application.targetFrameRate = targetFrameRate;
            Screen.orientation = screenOrientation;
            YarnView.ActiveStyle = yarnRenderStyle;
            YarnColorPalette.SetActivePalettes(yarnPalettes);
            LevelCatalog.SetActiveDatabase(activeLevelDatabase);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (Application.isPlaying && Active == this)
            {
                LevelCatalog.SetActiveDatabase(activeLevelDatabase);
            }
        }
#endif
    }
}
