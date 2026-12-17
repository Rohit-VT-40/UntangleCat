using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UntangleCat.Core;
using UntangleCat.Data;
using UntangleCat.Visuals;
using Object = UnityEngine.Object;

namespace UntangleCat.Editor
{
    /// <summary>
    /// Renders an isolated, zero-scene-pollution live preview of a LevelData into the Unity Game View
    /// during Edit Mode (without entering Play Mode).
    /// </summary>
    internal sealed class UntangleLevelGamePreview : IDisposable
    {
        private const float ReferenceHalfWidth = 3.55f;
        private const float ReferenceHalfHeight = 4.60f;
        private const int CurveSegments = 32;

        private static readonly int PropYarnColor = Shader.PropertyToID("_YarnColor");
        private static readonly int PropOutlineColor = Shader.PropertyToID("_OutlineColor");
        private static readonly int PropStitchColor = Shader.PropertyToID("_StitchColor");
        private static readonly int PropDashFreq = Shader.PropertyToID("_DashFreq");
        private static readonly int PropShadowColor = Shader.PropertyToID("_ShadowColor");
        private static readonly int PropHighlightColor = Shader.PropertyToID("_HighlightColor");
        private static readonly int PropTwistFreq = Shader.PropertyToID("_TwistFreq");
        private static readonly int PropHoverGlow = Shader.PropertyToID("_HoverGlow");
        private static readonly int PropAlpha = Shader.PropertyToID("_Alpha");

        private static readonly Color DefaultYarnShadowColor = new Color(0.22f, 0.14f, 0.09f, 0.12f);
        private static readonly Color DefaultCatHeadBaseColor = new Color(1.0f, 0.992f, 0.976f, 1f);
        private static readonly Color DefaultCatShadowColor = new Color(0.22f, 0.14f, 0.08f, 0.16f);
        private static readonly Color DefaultMatPawTint = new Color(0.80f, 0.67f, 0.55f, 0.44f);
        private static readonly Color DefaultWoodFallback = new Color(0.84f, 0.55f, 0.28f, 1f);

        private Scene _previewScene;
        private bool _hasPreviewScene;
        private GameObject _worldRoot;
        private Camera _previewCam;
        private RenderTexture _previewRT;

        private GameObject _overlayCanvasGo;
        private RawImage _overlayImage;

        private readonly List<Object> _ownedAssets = new List<Object>(128);
        private readonly List<Vector3> _verts = new List<Vector3>((CurveSegments + 1) * 3);
        private readonly List<Vector2> _uvs = new List<Vector2>((CurveSegments + 1) * 3);
        private readonly List<int> _tris = new List<int>(CurveSegments * 12);
        private readonly List<Vector3> _shadowList = new List<Vector3>(CurveSegments + 1);

        private int _lastWidth = -1;
        private int _lastHeight = -1;
        private Material _unlitSpriteMat;

        public bool IsActive => _hasPreviewScene && _overlayCanvasGo != null;

        public Vector2 GetCurrentGameViewSize()
        {
            Vector2 size = Handles.GetMainGameViewSize();
            int w = Mathf.Clamp(Mathf.RoundToInt(size.x), 64, 4096);
            int h = Mathf.Clamp(Mathf.RoundToInt(size.y), 64, 4096);
            return new Vector2(w, h);
        }

        public bool HasGameViewSizeChanged()
        {
            if (!IsActive) return false;
            Vector2 size = GetCurrentGameViewSize();
            return Mathf.RoundToInt(size.x) != _lastWidth || Mathf.RoundToInt(size.y) != _lastHeight;
        }

        public void Render(LevelData level, GameSettings settings, HashSet<int> hiddenStrandIds, int selectedStrandId, bool fitWholeBoard)
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Dispose();
                return;
            }

            if (level == null) return;

            EnsureSetup();
            RebuildSceneContents(level, settings, hiddenStrandIds, selectedStrandId, fitWholeBoard);

            if (_previewCam != null && _previewRT != null)
            {
                _previewCam.Render();
                if (_overlayImage != null)
                {
                    _overlayImage.texture = _previewRT;
                }
            }

            RepaintGameView();
        }

        public void Dispose()
        {
            ClearWorldObjects();

            if (_overlayCanvasGo != null)
            {
                Object.DestroyImmediate(_overlayCanvasGo);
                _overlayCanvasGo = null;
                _overlayImage = null;
            }

            if (_previewRT != null)
            {
                _previewRT.Release();
                Object.DestroyImmediate(_previewRT);
                _previewRT = null;
            }

            if (_hasPreviewScene)
            {
                if (_previewScene.IsValid())
                {
                    EditorSceneManager.ClosePreviewScene(_previewScene);
                }
                _hasPreviewScene = false;
            }

            _worldRoot = null;
            _previewCam = null;
            _unlitSpriteMat = null;
            _lastWidth = -1;
            _lastHeight = -1;

            RepaintGameView();
        }

        private void EnsureSetup()
        {
            if (!_hasPreviewScene || !_previewScene.IsValid())
            {
                _previewScene = EditorSceneManager.NewPreviewScene();
                _hasPreviewScene = true;
            }

            Vector2 size = GetCurrentGameViewSize();
            int w = Mathf.RoundToInt(size.x);
            int h = Mathf.RoundToInt(size.y);

            if (_previewRT == null || _lastWidth != w || _lastHeight != h)
            {
                if (_previewRT != null)
                {
                    _previewRT.Release();
                    Object.DestroyImmediate(_previewRT);
                }
                _previewRT = new RenderTexture(w, h, 16, RenderTextureFormat.Default)
                {
                    name = "UntangleCat_EditorGamePreviewRT",
                    hideFlags = HideFlags.HideAndDontSave
                };
                _previewRT.Create();
                _lastWidth = w;
                _lastHeight = h;
            }

            if (_previewCam == null)
            {
                var camGo = new GameObject("UntanglePreviewCam")
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                SceneManager.MoveGameObjectToScene(camGo, _previewScene);
                _previewCam = camGo.AddComponent<Camera>();
                _previewCam.scene = _previewScene;
                _previewCam.enabled = false;
                _previewCam.orthographic = true;
                _previewCam.clearFlags = CameraClearFlags.SolidColor;
                _previewCam.backgroundColor = DefaultWoodFallback;
                _previewCam.nearClipPlane = 0.3f;
                _previewCam.farClipPlane = 100f;
            }
            _previewCam.targetTexture = _previewRT;

            if (_overlayCanvasGo == null)
            {
                _overlayCanvasGo = new GameObject("UntangleCat_GamePreviewOverlay")
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                var canvas = _overlayCanvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 5000;

                var imgGo = new GameObject("PreviewImage")
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                imgGo.transform.SetParent(_overlayCanvasGo.transform, false);
                var rt = imgGo.AddComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;

                _overlayImage = imgGo.AddComponent<RawImage>();
                _overlayImage.raycastTarget = false;
                _overlayImage.color = Color.white;
            }
            _overlayImage.texture = _previewRT;
        }

        private void ClearWorldObjects()
        {
            if (_worldRoot != null)
            {
                Object.DestroyImmediate(_worldRoot);
                _worldRoot = null;
            }

            for (int i = 0; i < _ownedAssets.Count; i++)
            {
                if (_ownedAssets[i] != null)
                {
                    Object.DestroyImmediate(_ownedAssets[i]);
                }
            }
            _ownedAssets.Clear();
            _unlitSpriteMat = null;
        }

        private void RebuildSceneContents(
            LevelData level,
            GameSettings settings,
            HashSet<int> hiddenStrandIds,
            int selectedStrandId,
            bool fitWholeBoard)
        {
            ClearWorldObjects();

            _worldRoot = new GameObject("PreviewWorld")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            SceneManager.MoveGameObjectToScene(_worldRoot, _previewScene);

            if (settings != null && settings.yarnPalettes != null && settings.yarnPalettes.Count > 0)
            {
                YarnColorPalette.SetActivePalettes(settings.yarnPalettes);
            }

            Bounds bounds = ComputeBoardBounds(level);
            float aspect = Mathf.Max(0.45f, _lastWidth / (float)Mathf.Max(1, _lastHeight));
            float constantOrtho = Mathf.Max(ReferenceHalfHeight, ReferenceHalfWidth / aspect);
            float padX = 1.35f;
            float padY = 2.02f;
            float fullFitOrtho = Mathf.Max(constantOrtho, Mathf.Max(bounds.extents.y + padY, (bounds.extents.x + padX) / aspect));

            float ortho = fitWholeBoard ? fullFitOrtho : constantOrtho;
            Vector2 camCenter = new Vector2(bounds.center.x, bounds.center.y - 0.12f);

            _previewCam.orthographic = true;
            _previewCam.orthographicSize = ortho;
            _previewCam.transform.position = new Vector3(camCenter.x, camCenter.y, -10f);

            Shader spriteShader = ResolveSpriteShader(settings);
            _unlitSpriteMat = CreateOwnedMaterial(spriteShader, "PreviewSpriteUnlitMat");
            BuildTabletop(settings, spriteShader, bounds, camCenter, ortho * aspect, ortho);

            Shader yarnShader = ResolveYarnShader(settings, out YarnRenderStyle yarnStyle);
            Material shadowMat = CreateOwnedMaterial(spriteShader, "PreviewYarnShadowMat");

            float defaultCatScale = settings != null ? settings.catBaseScale : 0.78f;
            float catScale = level.nodeScale > 0f ? level.nodeScale : defaultCatScale;
            float relativeScale = defaultCatScale > 0.01f ? (catScale / defaultCatScale) : 1f;
            float widthScale = relativeScale < 0.99f ? Mathf.Max(0.22f, relativeScale * 0.72f) : 1f;
            Color catHeadBase = settings != null ? settings.catHeadBaseColor : DefaultCatHeadBaseColor;
            Color catShadow = settings != null ? settings.catShadowColor : DefaultCatShadowColor;
            Color hoverHalo = settings != null ? settings.hoverHaloColor : new Color(1f, 0.72f, 0.14f, 0.82f);

            float halfWidth = (settings != null ? settings.yarnHalfWidth : 0.098f) * widthScale;
            float shadowWidth = (settings != null ? settings.yarnShadowWidth : 0.195f) * widthScale;
            float shadowOx = (settings != null ? settings.yarnShadowOffset.x : 0.04f) * widthScale;
            float shadowOy = (settings != null ? settings.yarnShadowOffset.y : -0.06f) * widthScale;
            Color yarnShadowCol = settings != null ? settings.yarnShadowColor : DefaultYarnShadowColor;
            float freqFactor = Mathf.Lerp(1f, widthScale, 0.55f);
            float dashFreq = (settings != null ? settings.stitchedDashFrequency : 3.6f) / freqFactor;
            float twistFreq = (settings != null ? settings.twistedFrequency : 3.1f) / freqFactor;

            for (int i = 0; i < level.strands.Count; i++)
            {
                YarnStrandData s = level.strands[i];
                if (hiddenStrandIds != null && hiddenStrandIds.Contains(s.id)) continue;

                YarnColorPalette.PaletteEntry pal = YarnColorPalette.Get(s.colorIndex);
                bool isSelected = s.id == selectedStrandId;
                bool isLocked = BlockingSolver.IsStrandLocked(s, hiddenStrandIds);
                bool isKey = s.IsKeyModifier;
                int remainingIce = BlockingSolver.GetRemainingIceCount(s, hiddenStrandIds);
                bool isFrozen = remainingIce > 0;
                Color badgeColor = YarnColorPalette.ResolveModifierColor(s.modifierColor);

                BuildYarnPreview(
                    s,
                    pal,
                    yarnShader,
                    yarnStyle,
                    spriteShader,
                    shadowMat,
                    halfWidth,
                    shadowWidth,
                    shadowOx,
                    shadowOy,
                    yarnShadowCol,
                    dashFreq,
                    twistFreq,
                    isSelected,
                    isLocked,
                    isFrozen);

                BuildCatPreview(s.startPos, s.colorIndex, s.layerOrder, pal, settings, catScale, catHeadBase, catShadow, hoverHalo, isSelected, isLocked, isKey, badgeColor, remainingIce);
                BuildCatPreview(s.endPos, s.colorIndex, s.layerOrder, pal, settings, catScale, catHeadBase, catShadow, hoverHalo, isSelected, isLocked, isKey, badgeColor, remainingIce);
            }
        }

        private Bounds ComputeBoardBounds(LevelData level)
        {
            if (level.strands == null || level.strands.Count == 0)
            {
                float w = Mathf.Max(2f, (Mathf.Max(3, level.gridCols) - 1) * LevelCatalog.GridStep);
                float h = Mathf.Max(2f, (Mathf.Max(3, level.gridRows) - 1) * LevelCatalog.GridStep);
                return new Bounds(Vector3.zero, new Vector3(w, h, 0f));
            }

            Bounds b = new Bounds(level.strands[0].startPos, Vector3.zero);
            for (int i = 0; i < level.strands.Count; i++)
            {
                YarnStrandData s = level.strands[i];
                if (s.HasPath)
                {
                    for (int p = 0; p < s.path.Length; p++)
                    {
                        b.Encapsulate(s.path[p]);
                    }
                }
                else
                {
                    b.Encapsulate(s.startPos);
                    b.Encapsulate(s.endPos);
                    b.Encapsulate(BezierUtility.Evaluate(s, 0.25f));
                    b.Encapsulate(BezierUtility.Evaluate(s, 0.50f));
                    b.Encapsulate(BezierUtility.Evaluate(s, 0.75f));
                }
            }
            return b;
        }

        private void BuildTabletop(
            GameSettings settings,
            Shader spriteShader,
            Bounds boardBounds,
            Vector2 camPos,
            float halfW,
            float ortho)
        {
            TabletopSpriteSet sprites = settings != null ? settings.tabletopSprites : null;
            if (sprites == null) sprites = Resources.Load<TabletopSpriteSet>("TabletopSprites");

            float tilesPerHeight = settings != null ? settings.woodTilesPerScreenHeight : 1.60f;
            float matPadX = settings != null ? settings.matPadding.x : 1.65f;
            float matPadY = settings != null ? settings.matPadding.y : 1.65f;
            Color matPawTint = settings != null ? settings.matPawTint : DefaultMatPawTint;

            // Wooden backdrop quad
            float w = halfW * 2.2f;
            float h = ortho * 2.2f;
            float hx = w * 0.5f;
            float hy = h * 0.5f;
            float tileWorldSize = (ortho * 2f) / Mathf.Max(0.2f, tilesPerHeight);
            float uSpan = w / tileWorldSize;
            float vSpan = h / tileWorldSize;

            var woodMesh = new Mesh { name = "PreviewWoodMesh", hideFlags = HideFlags.HideAndDontSave };
            woodMesh.vertices = new[]
            {
                new Vector3(-hx, -hy, 0f),
                new Vector3( hx, -hy, 0f),
                new Vector3( hx,  hy, 0f),
                new Vector3(-hx,  hy, 0f)
            };
            woodMesh.uv = new[]
            {
                new Vector2(0.5f - uSpan * 0.5f, 0.5f - vSpan * 0.5f),
                new Vector2(0.5f + uSpan * 0.5f, 0.5f - vSpan * 0.5f),
                new Vector2(0.5f + uSpan * 0.5f, 0.5f + vSpan * 0.5f),
                new Vector2(0.5f - uSpan * 0.5f, 0.5f + vSpan * 0.5f)
            };
            woodMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            woodMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            woodMesh.RecalculateBounds();
            _ownedAssets.Add(woodMesh);

            Material woodMat = CreateOwnedMaterial(spriteShader, "PreviewWoodMat");
            if (sprites != null && sprites.woodPlanksTile != null)
            {
                woodMat.mainTexture = sprites.woodPlanksTile.texture;
            }
            else
            {
                woodMat.color = DefaultWoodFallback;
            }

            var woodGo = CreatePreviewChild("WoodTable", _worldRoot.transform);
            woodGo.transform.position = new Vector3(camPos.x, camPos.y, 10f);
            woodGo.AddComponent<MeshFilter>().sharedMesh = woodMesh;
            var woodMr = woodGo.AddComponent<MeshRenderer>();
            woodMr.sharedMaterial = woodMat;
            woodMr.sortingOrder = -300;
            woodMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            woodMr.receiveShadows = false;

            if (sprites != null && sprites.woodVignette != null)
            {
                var vigSr = CreateSpriteObj("WoodVignette", _worldRoot.transform, sprites.woodVignette, Color.white, -299);
                vigSr.transform.position = new Vector3(camPos.x, camPos.y, 9.5f);
                vigSr.transform.localScale = new Vector3(w, h, 1f);
            }

            // Knitted carpet mat
            float matW = Mathf.Max(4.80f, boardBounds.size.x + matPadX);
            float matH = Mathf.Max(3.55f, boardBounds.size.y + matPadY);
            float cornerR = Mathf.Clamp(Mathf.Min(matW, matH) * 0.135f, 0.42f, 0.62f);

            var matRoot = CreatePreviewChild("KnittedMat", _worldRoot.transform);
            matRoot.transform.position = new Vector3(boardBounds.center.x, boardBounds.center.y, 5f);

            if (sprites != null && sprites.carpetShadow != null)
            {
                var shSr = CreateSpriteObj("MatShadow", matRoot.transform, sprites.carpetShadow, Color.white, -205);
                shSr.transform.localPosition = new Vector3(0.04f, -0.12f, 0.02f);
                shSr.drawMode = SpriteDrawMode.Sliced;
                shSr.size = new Vector2(matW + 0.44f, matH + 0.44f);
            }
            if (sprites != null && sprites.carpetMat != null)
            {
                var matSr = CreateSpriteObj("MatBody", matRoot.transform, sprites.carpetMat, Color.white, -200);
                matSr.drawMode = SpriteDrawMode.Tiled;
                matSr.tileMode = SpriteTileMode.Continuous;
                matSr.size = new Vector2(matW + 0.08f, matH + 0.08f);
            }

            if (sprites != null && sprites.pawWatermark != null)
            {
                float pawScale = Mathf.Clamp(Mathf.Min(matW, matH) * 0.108f, 0.44f, 0.62f);
                float pawInset = Mathf.Clamp(cornerR * 1.24f, 0.62f, 0.84f);
                float px = Mathf.Max(0.3f, matW * 0.5f - pawInset);
                float py = Mathf.Max(0.3f, matH * 0.5f - pawInset);

                PlaceMatPaw(matRoot.transform, sprites.pawWatermark, matPawTint, new Vector3(-px,  py, -0.02f), pawScale,  7f);
                PlaceMatPaw(matRoot.transform, sprites.pawWatermark, matPawTint, new Vector3( px,  py, -0.02f), pawScale, -7f);
                PlaceMatPaw(matRoot.transform, sprites.pawWatermark, matPawTint, new Vector3(-px, -py, -0.02f), pawScale, -6f);
                PlaceMatPaw(matRoot.transform, sprites.pawWatermark, matPawTint, new Vector3( px, -py, -0.02f), pawScale,  6f);
            }

            if (sprites == null) return;

            // Corner props
            float camLeft = camPos.x - halfW;
            float camRight = camPos.x + halfW;
            float camBottom = camPos.y - ortho;
            float camTop = camPos.y + ortho;
            float propUnit = Mathf.Min(halfW, ortho) * 0.28f;
            float edgePad = propUnit * 0.025f;

            if (sprites.leavesTopLeft != null)
            {
                var sr = CreateSpriteObj("Prop_LeavesTL", _worldRoot.transform, sprites.leavesTopLeft, Color.white, -255);
                sr.transform.position = new Vector3(camLeft - edgePad, camTop + edgePad, 7f);
                sr.transform.localScale = Vector3.one * (propUnit * 2.25f);
            }
            if (sprites.ginghamClothBottomRight != null)
            {
                var sr = CreateSpriteObj("Prop_GinghamClothBR", _worldRoot.transform, sprites.ginghamClothBottomRight, Color.white, -260);
                sr.transform.position = new Vector3(camRight + edgePad, camBottom - edgePad, 7f);
                sr.transform.localScale = Vector3.one * (propUnit * 2.65f);
            }

            float matLeft = boardBounds.center.x - matW * 0.5f;
            float matRight = boardBounds.center.x + matW * 0.5f;
            float matBottom = boardBounds.center.y - matH * 0.5f;
            float matTop = boardBounds.center.y + matH * 0.5f;
            float hudTopMargin = ortho * 0.18f;
            float hudBotMargin = ortho * 0.21f;
            float ballScale = propUnit * 1.48f;
            float cookieScale = propUnit * 1.32f;
            float freeTop = (camTop - hudTopMargin) - matTop;
            float freeSide = camRight - matRight;
            bool placeTopBottom = freeTop >= freeSide * 0.9f && freeTop > 0.35f * propUnit;

            if (sprites.yarnBallPink != null)
            {
                var sr = CreateSpriteObj("Prop_YarnBallPink", _worldRoot.transform, sprites.yarnBallPink, Color.white, -250);
                float x = placeTopBottom
                    ? Mathf.Min(camRight - 0.65f * propUnit, matRight - 0.08f * propUnit)
                    : Mathf.Clamp(matRight + 0.68f * propUnit, matRight + 0.32f, camRight - 0.56f * propUnit);
                float y = placeTopBottom
                    ? Mathf.Min(camTop - hudTopMargin - 0.45f * propUnit, matTop + 0.38f * propUnit)
                    : Mathf.Min(camTop - hudTopMargin - 0.42f * propUnit, matTop - 0.25f * propUnit);
                sr.transform.position = new Vector3(x, y, 7f);
                sr.transform.localScale = Vector3.one * ballScale;
                sr.transform.localRotation = Quaternion.Euler(0f, 0f, 6f);
            }
            if (sprites.yarnBallCream != null)
            {
                var sr = CreateSpriteObj("Prop_YarnBallCream", _worldRoot.transform, sprites.yarnBallCream, Color.white, -250);
                float x = placeTopBottom
                    ? Mathf.Max(camLeft + 0.68f * propUnit, matLeft + 0.12f * propUnit)
                    : Mathf.Clamp(matLeft - 0.72f * propUnit, camLeft + 0.56f * propUnit, matLeft - 0.32f);
                float y = placeTopBottom
                    ? Mathf.Max(camBottom + hudBotMargin + 0.48f * propUnit, matBottom - 0.42f * propUnit)
                    : Mathf.Max(camBottom + hudBotMargin + 0.46f * propUnit, matBottom + 0.32f * propUnit);
                sr.transform.position = new Vector3(x, y, 7f);
                sr.transform.localScale = Vector3.one * ballScale;
                sr.transform.localRotation = Quaternion.Euler(0f, 0f, -8f);
            }
            if (sprites.pawCookie != null)
            {
                var sr = CreateSpriteObj("Prop_PawCookie", _worldRoot.transform, sprites.pawCookie, Color.white, -250);
                float x = placeTopBottom
                    ? Mathf.Min(camRight - 0.68f * propUnit, matRight - 0.02f * propUnit)
                    : Mathf.Clamp(matRight + 0.72f * propUnit, matRight + 0.34f, camRight - 0.60f * propUnit);
                float y = placeTopBottom
                    ? Mathf.Max(camBottom + hudBotMargin + 0.52f * propUnit, matBottom - 0.40f * propUnit)
                    : Mathf.Max(camBottom + hudBotMargin + 0.48f * propUnit, matBottom + 0.38f * propUnit);
                sr.transform.position = new Vector3(x, y, 7f);
                sr.transform.localScale = Vector3.one * cookieScale;
            }
        }

        private void PlaceMatPaw(Transform parent, Sprite sprite, Color tint, Vector3 pos, float scale, float rotDeg)
        {
            var sr = CreateSpriteObj("MatPaw", parent, sprite, tint, -199);
            sr.transform.localPosition = pos;
            sr.transform.localScale = Vector3.one * scale;
            sr.transform.localRotation = Quaternion.Euler(0f, 0f, rotDeg);
        }

        private void BuildYarnPreview(
            YarnStrandData data,
            YarnColorPalette.PaletteEntry palette,
            Shader yarnShader,
            YarnRenderStyle yarnStyle,
            Shader spriteShader,
            Material shadowMat,
            float halfWidth,
            float shadowWidth,
            float shadowOx,
            float shadowOy,
            Color shadowColor,
            float dashFreq,
            float twistFreq,
            bool isSelected,
            bool isLocked,
            bool isFrozen)
        {
            int baseSort = data.layerOrder * 10;
            int segs = data.HasPath ? Mathf.Clamp(data.path.Length - 1, CurveSegments, 240) : CurveSegments;

            YarnRibbonBuilder.BuildRibbon(
                data,
                0f,
                1f,
                segs,
                halfWidth,
                shadowOx,
                shadowOy,
                _verts,
                _uvs,
                _tris,
                _shadowList);

            if (_verts.Count == 0 || _tris.Count == 0) return;

            // Shadow line
            var shGo = CreatePreviewChild($"YarnShadow_{data.id}", _worldRoot.transform);
            var lr = shGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.alignment = LineAlignment.TransformZ;
            lr.numCapVertices = 4;
            lr.numCornerVertices = 2;
            lr.startWidth = shadowWidth;
            lr.endWidth = shadowWidth;
            lr.startColor = shadowColor;
            lr.endColor = shadowColor;
            lr.sharedMaterial = shadowMat;
            lr.sortingOrder = baseSort;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.positionCount = _shadowList.Count;
            lr.SetPositions(_shadowList.ToArray());

            // Yarn ribbon mesh
            var mesh = new Mesh { name = $"PreviewYarnMesh_{data.id}", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(_verts);
            mesh.SetUVs(0, _uvs);
            mesh.SetTriangles(_tris, 0);
            mesh.RecalculateBounds();
            _ownedAssets.Add(mesh);

            Color frostMain = isFrozen ? Color.Lerp(palette.YarnMain, new Color(0.74f, 0.92f, 1.0f, 1f), 0.32f) : palette.YarnMain;
            Color frostOutline = isFrozen ? Color.Lerp(palette.YarnOutline, new Color(0.18f, 0.52f, 0.72f, 1f), 0.35f) : palette.YarnOutline;
            float alpha = isLocked ? 0.56f : (isFrozen ? 0.80f : 1f);

            Material mat;
            if (yarnShader != null && yarnShader.isSupported)
            {
                mat = CreateOwnedMaterial(yarnShader, $"PreviewYarnMat_{data.id}");
                if (yarnStyle == YarnRenderStyle.Stitched)
                {
                    mat.SetColor(PropYarnColor, Color.Lerp(frostMain, Color.white, 0.10f));
                    mat.SetColor(PropOutlineColor, Color.Lerp(frostOutline, frostMain, 0.20f));
                    mat.SetColor(PropStitchColor, Color.Lerp(frostMain, Color.white, 0.72f));
                    mat.SetFloat(PropDashFreq, dashFreq);
                }
                else
                {
                    mat.SetColor(PropYarnColor, Color.Lerp(frostMain, Color.white, 0.08f));
                    mat.SetColor(PropShadowColor, Color.Lerp(frostOutline, new Color(0.16f, 0.07f, 0.14f, 1f), 0.22f));
                    mat.SetColor(PropHighlightColor, Color.Lerp(frostMain, Color.white, 0.72f));
                    mat.SetColor(PropOutlineColor, Color.Lerp(frostOutline, new Color(0.18f, 0.11f, 0.10f, 1f), 0.28f));
                    mat.SetFloat(PropTwistFreq, twistFreq);
                }
                mat.SetFloat(PropHoverGlow, isSelected ? 0.65f : 0f);
                mat.SetFloat(PropAlpha, alpha);
            }
            else
            {
                mat = CreateOwnedMaterial(spriteShader, $"PreviewYarnFallback_{data.id}");
                mat.mainTexture = SpriteLibrary.YarnTexture;
                Color col = frostMain;
                col.a = alpha;
                mat.color = col;
            }

            var yarnGo = CreatePreviewChild($"YarnMesh_{data.id}", _worldRoot.transform);
            yarnGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = yarnGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.sortingOrder = baseSort + 2;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private void BuildCatPreview(
            Vector2 pos,
            int colorIndex,
            int layerOrder,
            YarnColorPalette.PaletteEntry palette,
            GameSettings settings,
            float catScale,
            Color headBaseCol,
            Color shadowCol,
            Color haloCol,
            bool isSelected,
            bool isLocked,
            bool isKey,
            Color badgeColor,
            int remainingIce)
        {
            int baseSort = 220 + layerOrder * 10 + 3;
            int patternIdx = ((colorIndex % 4) + 4) % 4;
            Color patchCol = Color.Lerp(palette.YarnMain, Color.white, 0.08f);
            Color outlineCol = Color.Lerp(palette.YarnOutline, palette.YarnMain, 0.20f);
            bool frozen = remainingIce > 0;
            Color effectiveHead = isLocked
                ? Color.Lerp(headBaseCol, new Color(0.75f, 0.72f, 0.70f, 1f), 0.35f)
                : (frozen ? Color.Lerp(headBaseCol, new Color(0.84f, 0.95f, 1.0f, 1f), 0.48f) : headBaseCol);

            var root = CreatePreviewChild("CatPreview", _worldRoot.transform);
            root.transform.localPosition = new Vector3(pos.x, pos.y, 0f);
            root.transform.localScale = new Vector3(catScale, catScale, catScale);

            Sprite softShadow = settings != null && settings.softShadow != null ? settings.softShadow : SpriteLibrary.SoftShadow;
            Sprite haloRing = settings != null && settings.haloRing != null ? settings.haloRing : SpriteLibrary.HaloRing;
            Sprite catBase = settings != null && settings.catBase != null ? settings.catBase : SpriteLibrary.CatBase;
            Sprite catMarking = (settings != null && settings.catMarkings != null && patternIdx < settings.catMarkings.Length && settings.catMarkings[patternIdx] != null)
                ? settings.catMarkings[patternIdx]
                : SpriteLibrary.GetCatMarking(patternIdx);
            Sprite catOutline = settings != null && settings.catOutlineRing != null ? settings.catOutlineRing : SpriteLibrary.CatOutlineRing;
            Sprite catFace = settings != null && settings.catFaceOverlay != null ? settings.catFaceOverlay : SpriteLibrary.CatFaceOverlay;
            Sprite catEyes = settings != null && settings.catEyesOpen != null ? settings.catEyesOpen : SpriteLibrary.CatEyesOpen;

            var sh = CreateSpriteObj("Shadow", root.transform, softShadow, shadowCol, baseSort);
            sh.transform.localPosition = new Vector3(0.04f, -0.07f, 0f);
            sh.transform.localScale = new Vector3(1.12f, 1.12f, 1.12f);

            if (isSelected && haloRing != null)
            {
                var halo = CreateSpriteObj("Halo", root.transform, haloRing, haloCol, baseSort + 1);
                halo.transform.localScale = new Vector3(1.24f, 1.24f, 1.24f);
            }

            CreateSpriteObj("HeadBase", root.transform, catBase, effectiveHead, baseSort + 2);
            CreateSpriteObj("Marking", root.transform, catMarking, patchCol, baseSort + 3);
            CreateSpriteObj("OutlineRing", root.transform, catOutline, outlineCol, baseSort + 4);
            CreateSpriteObj("FaceOverlay", root.transform, catFace, Color.white, baseSort + 5);
            CreateSpriteObj("Eyes", root.transform, catEyes, Color.white, baseSort + 6);
            if (frozen)
            {
                CreateSpriteObj("IceOverlay", root.transform, SpriteLibrary.IceOverlay, Color.white, baseSort + 7);
                var ib = CreateSpriteObj("IceBadge", root.transform, SpriteLibrary.IceBadge, Color.white, baseSort + 8);
                ib.transform.localPosition = new Vector3(0f, -0.04f, 0f);
                ib.transform.localScale = new Vector3(0.46f, 0.46f, 0.46f);
                if (remainingIce < 10)
                {
                    var d = CreateSpriteObj("IceDigitA", root.transform, SpriteLibrary.GetDigitSprite(remainingIce), Color.white, baseSort + 9);
                    d.transform.localPosition = new Vector3(0f, -0.04f, 0f);
                    d.transform.localScale = new Vector3(0.26f, 0.26f, 0.26f);
                }
                else
                {
                    int clamped = Mathf.Min(remainingIce, 99);
                    var dA = CreateSpriteObj("IceDigitA", root.transform, SpriteLibrary.GetDigitSprite(clamped / 10), Color.white, baseSort + 9);
                    dA.transform.localPosition = new Vector3(-0.072f, -0.04f, 0f);
                    dA.transform.localScale = new Vector3(0.20f, 0.20f, 0.20f);
                    var dB = CreateSpriteObj("IceDigitB", root.transform, SpriteLibrary.GetDigitSprite(clamped % 10), Color.white, baseSort + 9);
                    dB.transform.localPosition = new Vector3(0.072f, -0.04f, 0f);
                    dB.transform.localScale = new Vector3(0.20f, 0.20f, 0.20f);
                }
            }
            if (isLocked || isKey)
            {
                var bg = CreateSpriteObj("BadgeBg", root.transform, SpriteLibrary.BadgeCircle, Color.white, baseSort + 8);
                bg.transform.localPosition = new Vector3(0.25f, -0.24f, 0f);
                bg.transform.localScale = new Vector3(0.42f, 0.42f, 0.42f);

                Sprite icon = isKey ? SpriteLibrary.KeyIcon : SpriteLibrary.LockIcon;
                float iconScale = isKey ? 0.28f : 0.26f;
                var lk = CreateSpriteObj(isKey ? "KeyBadge" : "LockBadge", root.transform, icon, badgeColor, baseSort + 9);
                lk.transform.localPosition = new Vector3(0.25f, -0.24f, 0f);
                lk.transform.localScale = new Vector3(iconScale, iconScale, iconScale);
            }
        }

        private GameObject CreatePreviewChild(string objName, Transform parent)
        {
            var go = new GameObject(objName)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            go.transform.SetParent(parent, false);
            return go;
        }

        private SpriteRenderer CreateSpriteObj(string objName, Transform parent, Sprite sprite, Color color, int sortingOrder)
        {
            var go = CreatePreviewChild(objName, parent);
            var sr = go.AddComponent<SpriteRenderer>();
            if (_unlitSpriteMat != null)
            {
                sr.sharedMaterial = _unlitSpriteMat;
            }
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = sortingOrder;
            return sr;
        }

        private Material CreateOwnedMaterial(Shader shader, string matName)
        {
            var mat = new Material(shader)
            {
                name = matName,
                hideFlags = HideFlags.HideAndDontSave
            };
            _ownedAssets.Add(mat);
            return mat;
        }

        private static Shader ResolveSpriteShader(GameSettings settings)
        {
            if (settings != null && settings.spriteUnlitShader != null) return settings.spriteUnlitShader;
            Shader s = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            return s != null ? s : Shader.Find("Sprites/Default");
        }

        private static Shader ResolveYarnShader(GameSettings settings, out YarnRenderStyle style)
        {
            style = settings != null ? settings.yarnRenderStyle : YarnRenderStyle.Stitched;
            if (style == YarnRenderStyle.Stitched)
            {
                if (settings != null && settings.stitchedYarnShader != null) return settings.stitchedYarnShader;
                Shader s = Resources.Load<Shader>("Shaders/StitchedYarn");
                return s != null ? s : Shader.Find("UntangleCat/StitchedYarn");
            }
            if (settings != null && settings.twistedYarnShader != null) return settings.twistedYarnShader;
            Shader ts = Resources.Load<Shader>("Shaders/TwistedYarn");
            return ts != null ? ts : Shader.Find("UntangleCat/TwistedYarn");
        }

        private static void RepaintGameView()
        {
            InternalEditorUtility.RepaintAllViews();
        }
    }
}
