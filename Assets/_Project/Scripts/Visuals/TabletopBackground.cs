using UnityEngine;
using UntangleCat.Data;

namespace UntangleCat.Visuals
{
    /// <summary>
    /// Renders the wooden tabletop, 9-sliced/tiled knitted stitched carpet with corner paws,
    /// and corner props purely from pre-baked PNG sprites (zero per-frame procedural shaders).
    /// </summary>
    public class TabletopBackground : MonoBehaviour
    {
        private const float MinMatWidth = 4.80f;
        private const float MinMatHeight = 3.55f;

        private static readonly Color DefaultMatPawTint = new Color(0.80f, 0.67f, 0.55f, 0.44f);
        private static Shader _cachedSpriteShader;

        private GameSettings _settings;
        private float WoodTilesPerScreenHeight => _settings != null ? _settings.woodTilesPerScreenHeight : 1.60f;
        private float MatPaddingX => _settings != null ? _settings.matPadding.x : 1.65f;
        private float MatPaddingY => _settings != null ? _settings.matPadding.y : 1.65f;
        private Color MatPawTint => _settings != null ? _settings.matPawTint : DefaultMatPawTint;

        [Header("Serialized Assets")]
        [SerializeField] private TabletopSpriteSet _sprites;
        [SerializeField] private Shader _spriteShader;

        private Transform _woodTransform;
        private Mesh _woodMesh;
        private Material _woodMaterial;
        private readonly Vector3[] _woodVerts = new Vector3[4];
        private readonly Vector2[] _woodUvs = new Vector2[4];
        private SpriteRenderer _vignetteRenderer;

        private Transform _matTransform;
        private SpriteRenderer _matRenderer;
        private SpriteRenderer _matShadowRenderer;
        private readonly SpriteRenderer[] _matPaws = new SpriteRenderer[4];

        private SpriteRenderer _leavesTl;
        private SpriteRenderer _clothBr;
        private SpriteRenderer _yarnPink;
        private SpriteRenderer _yarnCream;
        private SpriteRenderer _pawCookie;

        private readonly Vector3[] _propBasePos = new Vector3[5];
        private readonly bool[] _propHasBase = new bool[5];
        private float _currentZoom = 1f;

        private Camera _cam;
        private Bounds _lastBounds;
        private bool _hasLayout;

        public void Initialize(Camera mainCam, GameSettings settings = null)
        {
            _settings = settings;
            _cam = mainCam != null ? mainCam : Camera.main;
            if (_sprites == null && _settings != null)
                _sprites = _settings.tabletopSprites;
            if (_sprites == null)
                _sprites = Resources.Load<TabletopSpriteSet>("TabletopSprites");

            BuildWoodBackdrop();
            BuildKnittedCarpet();
            BuildCornerProps();
        }

        public void UpdateLayout(Camera mainCam, Bounds boardBounds)
        {
            if (mainCam != null) _cam = mainCam;
            if (_cam == null) _cam = Camera.main;
            if (_cam == null) return;

            _lastBounds = boardBounds;
            _hasLayout = true;

            float ortho = _cam.orthographicSize;
            float aspect = Mathf.Max(0.45f, _cam.aspect);
            float halfW = ortho * aspect;
            Vector3 camPos = _cam.transform.position;

            UpdateWoodBackdrop(camPos, halfW, ortho);
            UpdateKnittedCarpet(boardBounds, out float matW, out float matH);
            UpdateCornerProps(camPos, halfW, ortho, boardBounds.center, matW, matH);
            SetBoardZoomAndPan(boardBounds.center, _currentZoom, Vector2.zero);
        }

        public void RefreshIfHasLayout()
        {
            if (_hasLayout)
            {
                UpdateLayout(_cam, _lastBounds);
            }
        }

        /// <summary>
        /// Scales and translates ONLY the white knitted carpet together with the board's cats/yarns,
        /// leaving the wooden table, camera, and HUD fixed, while smoothly fading corner props out when zoomed in.
        /// </summary>
        public void SetBoardZoomAndPan(Vector2 pivot, float zoom, Vector2 panOffset)
        {
            _currentZoom = Mathf.Max(0.35f, zoom);

            if (_matTransform != null)
            {
                _matTransform.localPosition = new Vector3(pivot.x + panOffset.x, pivot.y + panOffset.y, 5f);
                _matTransform.localScale = new Vector3(_currentZoom, _currentZoom, 1f);
            }

            float fadeT = Mathf.Clamp01((_currentZoom - 1.02f) / 0.28f);
            float propAlpha = 1f - fadeT;
            ApplyPropZoomVisual(0, _leavesTl, propAlpha, fadeT, new Vector2(-0.35f, 0.35f));
            ApplyPropZoomVisual(1, _clothBr, propAlpha, fadeT, new Vector2(0.35f, -0.35f));
            ApplyPropZoomVisual(2, _yarnPink, propAlpha, fadeT, new Vector2(0.45f, 0.25f));
            ApplyPropZoomVisual(3, _yarnCream, propAlpha, fadeT, new Vector2(-0.45f, -0.25f));
            ApplyPropZoomVisual(4, _pawCookie, propAlpha, fadeT, new Vector2(0.45f, -0.25f));

            enabled = _leavesTl != null && _leavesTl.enabled;
        }

        private void ApplyPropZoomVisual(int idx, SpriteRenderer sr, float alpha, float slideT, Vector2 pushDir)
        {
            if (sr == null) return;
            bool visible = sr.sprite != null && alpha > 0.005f;
            sr.enabled = visible;
            if (!visible) return;

            if (_propHasBase[idx])
            {
                Vector3 basePos = _propBasePos[idx];
                sr.transform.position = new Vector3(
                    basePos.x + pushDir.x * slideT,
                    basePos.y + pushDir.y * slideT,
                    basePos.z);
            }

            Color c = sr.color;
            c.a = alpha;
            sr.color = c;
        }

        private void Update()
        {
            if (_leavesTl != null && _leavesTl.enabled)
            {
                float sway = Mathf.Sin(Time.time * 1.15f) * 1.6f;
                _leavesTl.transform.localRotation = Quaternion.Euler(0f, 0f, sway);
            }
        }

        private void BuildWoodBackdrop()
        {
            var woodGo = new GameObject("WoodTable");
            woodGo.transform.SetParent(transform, false);
            _woodTransform = woodGo.transform;

            _woodMesh = new Mesh { name = "WoodTableMesh" };
            _woodMesh.MarkDynamic();
            _woodMesh.vertices = new Vector3[4];
            _woodMesh.uv = new Vector2[4];
            _woodMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            _woodMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };

            var mf = woodGo.AddComponent<MeshFilter>();
            mf.sharedMesh = _woodMesh;

            if (_spriteShader != null)
            {
                _cachedSpriteShader = _spriteShader;
            }
            else if (_settings != null && _settings.spriteUnlitShader != null)
            {
                _cachedSpriteShader = _settings.spriteUnlitShader;
            }
            else if (_cachedSpriteShader == null)
            {
                _cachedSpriteShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (_cachedSpriteShader == null) _cachedSpriteShader = Shader.Find("Sprites/Default");
            }

            _woodMaterial = new Material(_cachedSpriteShader);
            if (_sprites != null && _sprites.woodPlanksTile != null)
            {
                _woodMaterial.mainTexture = _sprites.woodPlanksTile.texture;
            }
            else
            {
                _woodMaterial.color = new Color(0.84f, 0.55f, 0.28f, 1f);
            }

            var mr = woodGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _woodMaterial;
            mr.sortingOrder = -300;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            var vigGo = new GameObject("WoodVignette");
            vigGo.transform.SetParent(transform, false);
            _vignetteRenderer = vigGo.AddComponent<SpriteRenderer>();
            _vignetteRenderer.sprite = _sprites != null ? _sprites.woodVignette : null;
            _vignetteRenderer.sortingOrder = -299;
            _vignetteRenderer.enabled = _vignetteRenderer.sprite != null;
        }

        private void BuildKnittedCarpet()
        {
            var matRoot = new GameObject("KnittedMat");
            matRoot.transform.SetParent(transform, false);
            _matTransform = matRoot.transform;

            var shadowGo = new GameObject("MatShadow");
            shadowGo.transform.SetParent(_matTransform, false);
            shadowGo.transform.localPosition = new Vector3(0.04f, -0.12f, 0.02f);
            _matShadowRenderer = shadowGo.AddComponent<SpriteRenderer>();
            _matShadowRenderer.sprite = _sprites != null ? _sprites.carpetShadow : null;
            _matShadowRenderer.drawMode = SpriteDrawMode.Sliced;
            _matShadowRenderer.sortingOrder = -205;
            _matShadowRenderer.enabled = _matShadowRenderer.sprite != null;

            var bodyGo = new GameObject("MatBody");
            bodyGo.transform.SetParent(_matTransform, false);
            _matRenderer = bodyGo.AddComponent<SpriteRenderer>();
            _matRenderer.sprite = _sprites != null ? _sprites.carpetMat : null;
            _matRenderer.drawMode = SpriteDrawMode.Tiled;
            _matRenderer.tileMode = SpriteTileMode.Continuous;
            _matRenderer.sortingOrder = -200;
            _matRenderer.enabled = _matRenderer.sprite != null;

            Sprite pawSprite = _sprites != null ? _sprites.pawWatermark : null;
            for (int i = 0; i < 4; i++)
            {
                var pawGo = new GameObject($"MatPaw_{i}");
                pawGo.transform.SetParent(_matTransform, false);
                var sr = pawGo.AddComponent<SpriteRenderer>();
                sr.sprite = pawSprite;
                sr.color = MatPawTint;
                sr.sortingOrder = -199;
                sr.enabled = pawSprite != null;
                _matPaws[i] = sr;
            }
        }

        private void BuildCornerProps()
        {
            _clothBr = CreateProp("Prop_GinghamClothBR", _sprites != null ? _sprites.ginghamClothBottomRight : null, -260);
            _leavesTl = CreateProp("Prop_LeavesTL", _sprites != null ? _sprites.leavesTopLeft : null, -255);
            _yarnPink = CreateProp("Prop_YarnBallPink", _sprites != null ? _sprites.yarnBallPink : null, -250);
            _yarnCream = CreateProp("Prop_YarnBallCream", _sprites != null ? _sprites.yarnBallCream : null, -250);
            _pawCookie = CreateProp("Prop_PawCookie", _sprites != null ? _sprites.pawCookie : null, -250);
        }

        private SpriteRenderer CreateProp(string objName, Sprite sprite, int sortingOrder)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = sortingOrder;
            sr.enabled = sprite != null;
            return sr;
        }

        private void UpdateWoodBackdrop(Vector3 camPos, float halfW, float ortho)
        {
            float w = halfW * 2.2f;
            float h = ortho * 2.2f;
            float hx = w * 0.5f;
            float hy = h * 0.5f;

            _woodVerts[0] = new Vector3(-hx, -hy, 0f);
            _woodVerts[1] = new Vector3( hx, -hy, 0f);
            _woodVerts[2] = new Vector3( hx,  hy, 0f);
            _woodVerts[3] = new Vector3(-hx,  hy, 0f);
            _woodMesh.vertices = _woodVerts;

            float tileWorldSize = (ortho * 2f) / WoodTilesPerScreenHeight;
            float uSpan = w / tileWorldSize;
            float vSpan = h / tileWorldSize;

            float uMin = 0.5f - uSpan * 0.5f;
            float uMax = 0.5f + uSpan * 0.5f;
            float vMin = 0.5f - vSpan * 0.5f;
            float vMax = 0.5f + vSpan * 0.5f;
            _woodUvs[0] = new Vector2(uMin, vMin);
            _woodUvs[1] = new Vector2(uMax, vMin);
            _woodUvs[2] = new Vector2(uMax, vMax);
            _woodUvs[3] = new Vector2(uMin, vMax);
            _woodMesh.uv = _woodUvs;
            _woodMesh.RecalculateBounds();
            _woodTransform.position = new Vector3(camPos.x, camPos.y, 10f);

            if (_vignetteRenderer != null && _vignetteRenderer.sprite != null)
            {
                _vignetteRenderer.transform.position = new Vector3(camPos.x, camPos.y, 9.5f);
                _vignetteRenderer.transform.localScale = new Vector3(w, h, 1f);
            }
        }

        private void UpdateKnittedCarpet(Bounds boardBounds, out float matW, out float matH)
        {
            matW = Mathf.Max(MinMatWidth, boardBounds.size.x + MatPaddingX);
            matH = Mathf.Max(MinMatHeight, boardBounds.size.y + MatPaddingY);
            float cornerR = Mathf.Clamp(Mathf.Min(matW, matH) * 0.135f, 0.42f, 0.62f);

            _matTransform.position = new Vector3(boardBounds.center.x, boardBounds.center.y, 5f);

            if (_matRenderer != null)
            {
                _matRenderer.size = new Vector2(matW + 0.08f, matH + 0.08f);
            }
            if (_matShadowRenderer != null)
            {
                _matShadowRenderer.size = new Vector2(matW + 0.44f, matH + 0.44f);
            }

            float pawScale = Mathf.Clamp(Mathf.Min(matW, matH) * 0.108f, 0.44f, 0.62f);
            float pawInset = Mathf.Clamp(cornerR * 1.24f, 0.62f, 0.84f);
            float px = Mathf.Max(0.3f, matW * 0.5f - pawInset);
            float py = Mathf.Max(0.3f, matH * 0.5f - pawInset);

            PlaceMatPaw(0, new Vector3(-px,  py, -0.02f), pawScale,  7f);
            PlaceMatPaw(1, new Vector3( px,  py, -0.02f), pawScale, -7f);
            PlaceMatPaw(2, new Vector3(-px, -py, -0.02f), pawScale, -6f);
            PlaceMatPaw(3, new Vector3( px, -py, -0.02f), pawScale,  6f);
        }

        private void PlaceMatPaw(int index, Vector3 localPos, float scale, float rotDeg)
        {
            SpriteRenderer sr = _matPaws[index];
            if (sr == null) return;
            sr.transform.localPosition = localPos;
            sr.transform.localScale = Vector3.one * scale;
            sr.transform.localRotation = Quaternion.Euler(0f, 0f, rotDeg);
        }

        private void UpdateCornerProps(
            Vector3 camPos,
            float halfW,
            float ortho,
            Vector3 matCenter,
            float matW,
            float matH)
        {
            float camLeft = camPos.x - halfW;
            float camRight = camPos.x + halfW;
            float camBottom = camPos.y - ortho;
            float camTop = camPos.y + ortho;

            float matLeft = matCenter.x - matW * 0.5f;
            float matRight = matCenter.x + matW * 0.5f;
            float matBottom = matCenter.y - matH * 0.5f;
            float matTop = matCenter.y + matH * 0.5f;

            float propUnit = Mathf.Min(halfW, ortho) * 0.28f;
            float edgePad = propUnit * 0.025f;
            float hudTopMargin = ortho * 0.18f;
            float hudBotMargin = ortho * 0.21f;

            if (_leavesTl != null)
            {
                _leavesTl.transform.position = new Vector3(camLeft - edgePad, camTop + edgePad, 7f);
                _leavesTl.transform.localScale = Vector3.one * (propUnit * 2.25f);
            }

            if (_clothBr != null)
            {
                _clothBr.transform.position = new Vector3(camRight + edgePad, camBottom - edgePad, 7f);
                _clothBr.transform.localScale = Vector3.one * (propUnit * 2.65f);
            }

            float ballScale = propUnit * 1.48f;
            float cookieScale = propUnit * 1.32f;

            float freeTop = (camTop - hudTopMargin) - matTop;
            float freeSide = camRight - matRight;
            bool placeTopBottom = freeTop >= freeSide * 0.9f && freeTop > 0.35f * propUnit;

            if (placeTopBottom)
            {
                if (_yarnPink != null)
                {
                    float x = Mathf.Min(camRight - 0.65f * propUnit, matRight - 0.08f * propUnit);
                    float y = Mathf.Min(camTop - hudTopMargin - 0.45f * propUnit, matTop + 0.38f * propUnit);
                    _yarnPink.transform.position = new Vector3(x, y, 7f);
                    _yarnPink.transform.localScale = Vector3.one * ballScale;
                    _yarnPink.transform.localRotation = Quaternion.Euler(0f, 0f, 6f);
                }

                if (_yarnCream != null)
                {
                    float x = Mathf.Max(camLeft + 0.68f * propUnit, matLeft + 0.12f * propUnit);
                    float y = Mathf.Max(camBottom + hudBotMargin + 0.48f * propUnit, matBottom - 0.42f * propUnit);
                    _yarnCream.transform.position = new Vector3(x, y, 7f);
                    _yarnCream.transform.localScale = Vector3.one * ballScale;
                    _yarnCream.transform.localRotation = Quaternion.Euler(0f, 0f, -8f);
                }

                if (_pawCookie != null)
                {
                    float x = Mathf.Min(camRight - 0.68f * propUnit, matRight - 0.02f * propUnit);
                    float y = Mathf.Max(camBottom + hudBotMargin + 0.52f * propUnit, matBottom - 0.40f * propUnit);
                    _pawCookie.transform.position = new Vector3(x, y, 7f);
                    _pawCookie.transform.localScale = Vector3.one * cookieScale;
                }
            }
            else
            {
                if (_yarnPink != null)
                {
                    float x = Mathf.Clamp(matRight + 0.68f * propUnit, matRight + 0.32f, camRight - 0.56f * propUnit);
                    float y = Mathf.Min(camTop - hudTopMargin - 0.42f * propUnit, matTop - 0.25f * propUnit);
                    _yarnPink.transform.position = new Vector3(x, y, 7f);
                    _yarnPink.transform.localScale = Vector3.one * ballScale;
                    _yarnPink.transform.localRotation = Quaternion.Euler(0f, 0f, 6f);
                }

                if (_yarnCream != null)
                {
                    float x = Mathf.Clamp(matLeft - 0.72f * propUnit, camLeft + 0.56f * propUnit, matLeft - 0.32f);
                    float y = Mathf.Max(camBottom + hudBotMargin + 0.46f * propUnit, matBottom + 0.32f * propUnit);
                    _yarnCream.transform.position = new Vector3(x, y, 7f);
                    _yarnCream.transform.localScale = Vector3.one * ballScale;
                    _yarnCream.transform.localRotation = Quaternion.Euler(0f, 0f, -8f);
                }

                if (_pawCookie != null)
                {
                    float x = Mathf.Clamp(matRight + 0.72f * propUnit, matRight + 0.34f, camRight - 0.60f * propUnit);
                    float y = Mathf.Max(camBottom + hudBotMargin + 0.48f * propUnit, matBottom + 0.38f * propUnit);
                    _pawCookie.transform.position = new Vector3(x, y, 7f);
                    _pawCookie.transform.localScale = Vector3.one * cookieScale;
                }
            }

            SavePropBase(0, _leavesTl);
            SavePropBase(1, _clothBr);
            SavePropBase(2, _yarnPink);
            SavePropBase(3, _yarnCream);
            SavePropBase(4, _pawCookie);
        }

        private void SavePropBase(int idx, SpriteRenderer sr)
        {
            if (sr != null)
            {
                _propBasePos[idx] = sr.transform.position;
                _propHasBase[idx] = true;
            }
            else
            {
                _propHasBase[idx] = false;
            }
        }

        private void OnDestroy()
        {
            if (_woodMesh != null) Destroy(_woodMesh);
            if (_woodMaterial != null) Destroy(_woodMaterial);
        }
    }
}
