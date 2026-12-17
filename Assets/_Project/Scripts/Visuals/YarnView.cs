using System.Collections.Generic;
using UnityEngine;
using UntangleCat.Core;
using UntangleCat.Data;

namespace UntangleCat.Visuals
{
    public enum YarnRenderStyle
    {
        Stitched,
        Twisted
    }

    /// <summary>
    /// Renders a single yarn strand as a procedural ribbon mesh using either the crisp
    /// StitchedYarn shader (dashed center stitch) or TwistedYarn shader (3D braided rope),
    /// paired with a soft drop shadow underneath. Supports pooling via Initialize().
    /// </summary>
    public class YarnView : MonoBehaviour
    {
        public static YarnRenderStyle ActiveStyle = YarnRenderStyle.Stitched;

        private const int DefaultCurveSegments = 32;
        private static readonly Color DefaultShadowColor = new Color(0.22f, 0.14f, 0.09f, 0.12f);

        private float DefaultCatScale => GameSettings.Active != null ? GameSettings.Active.catBaseScale : 0.78f;
        private float RelativeScale => (_nodeScale > 0f && DefaultCatScale > 0.01f) ? (_nodeScale / DefaultCatScale) : 1f;
        private float WidthScale => RelativeScale < 0.99f ? Mathf.Max(0.22f, RelativeScale * 0.72f) : 1f;
        private float HalfWidth => (GameSettings.Active != null ? GameSettings.Active.yarnHalfWidth : 0.098f) * WidthScale;
        private float ShadowWidth => (GameSettings.Active != null ? GameSettings.Active.yarnShadowWidth : 0.195f) * WidthScale;
        private float ShadowOffsetX => (GameSettings.Active != null ? GameSettings.Active.yarnShadowOffset.x : 0.04f) * WidthScale;
        private float ShadowOffsetY => (GameSettings.Active != null ? GameSettings.Active.yarnShadowOffset.y : -0.06f) * WidthScale;
        private Color ShadowColor => GameSettings.Active != null ? GameSettings.Active.yarnShadowColor : DefaultShadowColor;
        private float DashFreq => (GameSettings.Active != null ? GameSettings.Active.stitchedDashFrequency : 3.6f) / Mathf.Lerp(1f, WidthScale, 0.55f);
        private float TwistFreq => (GameSettings.Active != null ? GameSettings.Active.twistedFrequency : 3.1f) / Mathf.Lerp(1f, WidthScale, 0.55f);

        private static readonly int PropYarnColor = Shader.PropertyToID("_YarnColor");
        private static readonly int PropOutlineColor = Shader.PropertyToID("_OutlineColor");
        private static readonly int PropStitchColor = Shader.PropertyToID("_StitchColor");
        private static readonly int PropDashFreq = Shader.PropertyToID("_DashFreq");
        private static readonly int PropShadowColor = Shader.PropertyToID("_ShadowColor");
        private static readonly int PropHighlightColor = Shader.PropertyToID("_HighlightColor");
        private static readonly int PropTwistFreq = Shader.PropertyToID("_TwistFreq");
        private static readonly int PropHoverGlow = Shader.PropertyToID("_HoverGlow");
        private static readonly int PropAlpha = Shader.PropertyToID("_Alpha");

        private static Shader _cachedSpriteShader;
        private static Shader _cachedStitchedShader;
        private static Shader _cachedTwistedShader;
        private static Material _sharedShadowMaterial;

        private YarnStrandData _data;
        private LineRenderer _shadowLine;
        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private Mesh _ribbonMesh;
        private Material _yarnMaterial;
        private YarnRenderStyle _materialStyle;
        private bool _usingCustomShader;
        private bool _initialized;

        private int _curveSegments = DefaultCurveSegments;
        private float _nodeScale;
        private YarnColorPalette.PaletteEntry _palette;
        private bool _isLocked;
        private bool _isFrozen;
        private readonly List<Vector3> _verts = new List<Vector3>((DefaultCurveSegments + 1) * 3);
        private readonly List<Vector2> _uvs = new List<Vector2>((DefaultCurveSegments + 1) * 3);
        private readonly List<int> _tris = new List<int>(DefaultCurveSegments * 12);
        private readonly List<Vector3> _shadowList = new List<Vector3>(DefaultCurveSegments + 1);
        private Vector3[] _shadowArray = new Vector3[0];

        private float _tStart;
        private float _tEnd = 1f;
        private float _shakeTimer;
        private float _hoverTarget;
        private float _hoverCurrent;
        private Vector3 _baseLocalPos;

        public int StrandId => _data.id;
        public int LayerOrder => _data.layerOrder;
        public YarnStrandData Data => _data;

        public void Initialize(YarnStrandData data, float nodeScale = 0f)
        {
            _data = data;
            _nodeScale = nodeScale > 0f ? nodeScale : 0f;
            _curveSegments = data.HasPath ? Mathf.Clamp(data.path.Length - 1, DefaultCurveSegments, 320) : DefaultCurveSegments;

            _tStart = 0f;
            _tEnd = 1f;
            _shakeTimer = 0f;
            _hoverTarget = 0f;
            _hoverCurrent = 0f;
            _isLocked = false;
            _isFrozen = false;
            _baseLocalPos = Vector3.zero;
            transform.localPosition = _baseLocalPos;

            _palette = YarnColorPalette.Get(data.colorIndex);
            YarnColorPalette.PaletteEntry palette = _palette;
            int baseSort = data.layerOrder * 10;

            EnsureShaders();

            if (!_initialized)
            {
                _initialized = true;
                _shadowLine = CreateShadowLine("Shadow", _sharedShadowMaterial, ShadowWidth, ShadowColor, baseSort);

                var meshGo = new GameObject("YarnMesh");
                meshGo.transform.SetParent(transform, false);
                _meshFilter = meshGo.AddComponent<MeshFilter>();
                _meshRenderer = meshGo.AddComponent<MeshRenderer>();
                _meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _meshRenderer.receiveShadows = false;

                _ribbonMesh = new Mesh { name = $"YarnMesh_{data.id}" };
                _ribbonMesh.MarkDynamic();
                _meshFilter.sharedMesh = _ribbonMesh;
            }
            else
            {
                _shadowLine.sortingOrder = baseSort;
                _shadowLine.startWidth = ShadowWidth;
                _shadowLine.endWidth = ShadowWidth;
                _shadowLine.startColor = ShadowColor;
                _shadowLine.endColor = ShadowColor;
                _ribbonMesh.name = $"YarnMesh_{data.id}";
            }

            SetupYarnMaterial(palette);
            _meshRenderer.sharedMaterial = _yarnMaterial;
            _meshRenderer.sortingOrder = baseSort + 2;

            enabled = false;
            RebuildCurve();
        }

        private static void EnsureShaders()
        {
            if (_cachedSpriteShader == null && GameSettings.Active != null)
                _cachedSpriteShader = GameSettings.Active.spriteUnlitShader;
            if (_cachedSpriteShader == null)
            {
                _cachedSpriteShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (_cachedSpriteShader == null) _cachedSpriteShader = Shader.Find("Sprites/Default");
            }

            if (_sharedShadowMaterial == null && _cachedSpriteShader != null)
            {
                _sharedShadowMaterial = new Material(_cachedSpriteShader) { name = "SharedYarnShadowMat" };
            }
        }

        private void SetupYarnMaterial(YarnColorPalette.PaletteEntry palette)
        {
            Shader yarnShader;
            if (ActiveStyle == YarnRenderStyle.Stitched)
            {
                if (_cachedStitchedShader == null && GameSettings.Active != null)
                    _cachedStitchedShader = GameSettings.Active.stitchedYarnShader;
                if (_cachedStitchedShader == null)
                {
                    _cachedStitchedShader = Resources.Load<Shader>("Shaders/StitchedYarn");
                    if (_cachedStitchedShader == null) _cachedStitchedShader = Shader.Find("UntangleCat/StitchedYarn");
                }
                yarnShader = _cachedStitchedShader;
            }
            else
            {
                if (_cachedTwistedShader == null && GameSettings.Active != null)
                    _cachedTwistedShader = GameSettings.Active.twistedYarnShader;
                if (_cachedTwistedShader == null)
                {
                    _cachedTwistedShader = Resources.Load<Shader>("Shaders/TwistedYarn");
                    if (_cachedTwistedShader == null) _cachedTwistedShader = Shader.Find("UntangleCat/TwistedYarn");
                }
                yarnShader = _cachedTwistedShader;
            }

            if (yarnShader != null && yarnShader.isSupported)
            {
                if (_yarnMaterial == null || !_usingCustomShader || _materialStyle != ActiveStyle)
                {
                    if (_yarnMaterial != null) Destroy(_yarnMaterial);
                    _yarnMaterial = new Material(yarnShader);
                    _materialStyle = ActiveStyle;
                }
                _usingCustomShader = true;

                if (ActiveStyle == YarnRenderStyle.Stitched)
                {
                    _yarnMaterial.SetColor(PropYarnColor, Color.Lerp(palette.YarnMain, Color.white, 0.10f));
                    _yarnMaterial.SetColor(PropOutlineColor, Color.Lerp(palette.YarnOutline, palette.YarnMain, 0.20f));
                    _yarnMaterial.SetColor(PropStitchColor, Color.Lerp(palette.YarnMain, Color.white, 0.72f));
                    _yarnMaterial.SetFloat(PropDashFreq, DashFreq);
                }
                else
                {
                    _yarnMaterial.SetColor(PropYarnColor, Color.Lerp(palette.YarnMain, Color.white, 0.08f));
                    _yarnMaterial.SetColor(PropShadowColor, Color.Lerp(palette.YarnOutline, new Color(0.16f, 0.07f, 0.14f, 1f), 0.22f));
                    _yarnMaterial.SetColor(PropHighlightColor, Color.Lerp(palette.YarnMain, Color.white, 0.72f));
                    _yarnMaterial.SetColor(PropOutlineColor, Color.Lerp(palette.YarnOutline, new Color(0.18f, 0.11f, 0.10f, 1f), 0.28f));
                    _yarnMaterial.SetFloat(PropTwistFreq, TwistFreq);
                }

                _yarnMaterial.SetFloat(PropHoverGlow, 0f);
                _yarnMaterial.SetFloat(PropAlpha, 1f);
            }
            else
            {
                if (_yarnMaterial == null || _usingCustomShader)
                {
                    if (_yarnMaterial != null) Destroy(_yarnMaterial);
                    _yarnMaterial = new Material(_cachedSpriteShader);
                }
                _usingCustomShader = false;
                _yarnMaterial.mainTexture = SpriteLibrary.YarnTexture;
                _yarnMaterial.color = palette.YarnMain;
            }
        }

        private LineRenderer CreateShadowLine(string objName, Material mat, float width, Color color, int sortingOrder)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);

            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.alignment = LineAlignment.TransformZ;
            lr.numCapVertices = 4;
            lr.numCornerVertices = 2;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = color;
            lr.endColor = color;
            lr.sharedMaterial = mat;
            lr.sortingOrder = sortingOrder;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        public void SetTrim(float tStart, float tEnd)
        {
            _tStart = Mathf.Clamp01(tStart);
            _tEnd = Mathf.Clamp01(tEnd);
            RebuildCurve();
        }

        public void SetHovered(bool hovered)
        {
            float next = hovered ? 1f : 0f;
            if (Mathf.Approximately(_hoverTarget, next)) return;
            _hoverTarget = next;
            if (_usingCustomShader && !Mathf.Approximately(_hoverCurrent, _hoverTarget))
            {
                enabled = true;
            }
        }

        public void SetLocked(bool locked)
        {
            if (_isLocked == locked) return;
            _isLocked = locked;
            RefreshModifierAppearance();
        }

        public void SetIceFrozen(bool frozen)
        {
            if (_isFrozen == frozen) return;
            _isFrozen = frozen;
            RefreshModifierAppearance();
        }

        private void RefreshModifierAppearance()
        {
            if (_yarnMaterial == null) return;

            float alpha = _isLocked ? 0.56f : (_isFrozen ? 0.80f : 1f);
            Color frostMain = _isFrozen ? Color.Lerp(_palette.YarnMain, new Color(0.74f, 0.92f, 1.0f, 1f), 0.32f) : _palette.YarnMain;
            Color frostOutline = _isFrozen ? Color.Lerp(_palette.YarnOutline, new Color(0.18f, 0.52f, 0.72f, 1f), 0.35f) : _palette.YarnOutline;

            if (_usingCustomShader)
            {
                if (_materialStyle == YarnRenderStyle.Stitched)
                {
                    _yarnMaterial.SetColor(PropYarnColor, Color.Lerp(frostMain, Color.white, 0.10f));
                    _yarnMaterial.SetColor(PropOutlineColor, Color.Lerp(frostOutline, frostMain, 0.20f));
                    _yarnMaterial.SetColor(PropStitchColor, Color.Lerp(frostMain, Color.white, 0.72f));
                }
                else
                {
                    _yarnMaterial.SetColor(PropYarnColor, Color.Lerp(frostMain, Color.white, 0.08f));
                    _yarnMaterial.SetColor(PropShadowColor, Color.Lerp(frostOutline, new Color(0.16f, 0.07f, 0.14f, 1f), 0.22f));
                    _yarnMaterial.SetColor(PropHighlightColor, Color.Lerp(frostMain, Color.white, 0.72f));
                    _yarnMaterial.SetColor(PropOutlineColor, Color.Lerp(frostOutline, new Color(0.18f, 0.11f, 0.10f, 1f), 0.28f));
                }
                _yarnMaterial.SetFloat(PropAlpha, alpha);
            }
            else
            {
                Color c = frostMain;
                c.a = alpha;
                _yarnMaterial.color = c;
            }
        }

        public void SetDimmed(bool dimmed)
        {
            // Keep all yarns 100% solid, sculpted, and vibrant regardless of layer order.
        }

        public void PlayBlockedShake()
        {
            _shakeTimer = 0.40f;
            enabled = true;
        }

        private void Update()
        {
            bool stillAnimating = false;

            if (_usingCustomShader && !Mathf.Approximately(_hoverCurrent, _hoverTarget))
            {
                _hoverCurrent = Mathf.MoveTowards(_hoverCurrent, _hoverTarget, Time.deltaTime * 8f);
                _yarnMaterial.SetFloat(PropHoverGlow, _hoverCurrent);
                if (!Mathf.Approximately(_hoverCurrent, _hoverTarget))
                {
                    stillAnimating = true;
                }
            }

            if (_shakeTimer > 0f)
            {
                _shakeTimer -= Time.deltaTime;
                if (_shakeTimer > 0f)
                {
                    stillAnimating = true;
                    float progress = Mathf.Clamp01(_shakeTimer / 0.40f);
                    float offsetX = Mathf.Sin(Time.time * 72f) * 0.11f * progress;
                    float offsetY = Mathf.Cos(Time.time * 90f) * 0.025f * progress;
                    transform.localPosition = new Vector3(_baseLocalPos.x + offsetX, _baseLocalPos.y + offsetY, _baseLocalPos.z);
                }
                else
                {
                    transform.localPosition = _baseLocalPos;
                }
            }

            if (!stillAnimating)
            {
                enabled = false;
            }
        }

        private void RebuildCurve()
        {
            float span = Mathf.Abs(_tEnd - _tStart);
            if (span < 0.01f)
            {
                _shadowLine.positionCount = 0;
                _ribbonMesh.Clear();
                return;
            }

            YarnRibbonBuilder.BuildRibbon(
                _data,
                _tStart,
                _tEnd,
                _curveSegments,
                HalfWidth,
                ShadowOffsetX,
                ShadowOffsetY,
                _verts,
                _uvs,
                _tris,
                _shadowList);

            if (_verts.Count == 0 || _tris.Count == 0)
            {
                _shadowLine.positionCount = 0;
                _ribbonMesh.Clear();
                return;
            }

            _ribbonMesh.Clear();
            _ribbonMesh.SetVertices(_verts);
            _ribbonMesh.SetUVs(0, _uvs);
            _ribbonMesh.SetTriangles(_tris, 0);
            _ribbonMesh.RecalculateBounds();

            int ptCount = _shadowList.Count;
            if (_shadowArray.Length < ptCount)
            {
                _shadowArray = new Vector3[ptCount];
            }
            for (int i = 0; i < ptCount; i++)
            {
                _shadowArray[i] = _shadowList[i];
            }
            _shadowLine.positionCount = ptCount;
            _shadowLine.SetPositions(_shadowArray);
        }

        private void OnDestroy()
        {
            if (_ribbonMesh != null) Destroy(_ribbonMesh);
            if (_yarnMaterial != null) Destroy(_yarnMaterial);
        }
    }
}
