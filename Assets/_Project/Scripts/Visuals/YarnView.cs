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
    /// paired with a soft drop shadow underneath.
    /// </summary>
    public class YarnView : MonoBehaviour
    {
        public static YarnRenderStyle ActiveStyle = YarnRenderStyle.Stitched;

        private const int CurveSegments = 60;
        private const float HalfWidth = 0.098f;
        private const float ShadowOffsetX = 0.04f;
        private const float ShadowOffsetY = -0.06f;

        private static Shader _cachedSpriteShader;
        private static Shader _cachedStitchedShader;
        private static Shader _cachedTwistedShader;

        private YarnStrandData _data;
        private LineRenderer _shadowLine;
        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private Mesh _ribbonMesh;
        private Material _yarnMaterial;
        private Material _shadowMaterial;
        private bool _usingCustomShader;

        private readonly float[] _cumArc = new float[CurveSegments + 1];
        private readonly List<Vector3> _shadowPoints = new List<Vector3>(CurveSegments + 1);
        private readonly List<Vector3> _verts = new List<Vector3>((CurveSegments + 1) * 2);
        private readonly List<Vector2> _uvs = new List<Vector2>((CurveSegments + 1) * 2);
        private readonly List<int> _tris = new List<int>(CurveSegments * 6);

        private float _tStart;
        private float _tEnd = 1f;
        private float _shakeTimer;
        private float _hoverTarget;
        private float _hoverCurrent;
        private Vector3 _baseLocalPos;

        public int StrandId => _data.id;
        public int LayerOrder => _data.layerOrder;
        public YarnStrandData Data => _data;

        public void Initialize(YarnStrandData data)
        {
            _data = data;
            _tStart = 0f;
            _tEnd = 1f;
            _baseLocalPos = transform.localPosition;

            BuildArcLengthLookup();

            YarnColorPalette.PaletteEntry palette = YarnColorPalette.Get(data.colorIndex);
            int baseSort = data.layerOrder * 10;

            if (_cachedSpriteShader == null)
            {
                _cachedSpriteShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (_cachedSpriteShader == null) _cachedSpriteShader = Shader.Find("Sprites/Default");
            }
            Shader spriteShader = _cachedSpriteShader;

            _shadowMaterial = new Material(spriteShader);
            _shadowLine = CreateShadowLine("Shadow", _shadowMaterial, 0.195f, new Color(0.22f, 0.14f, 0.09f, 0.12f), baseSort);

            Shader yarnShader;
            if (ActiveStyle == YarnRenderStyle.Stitched)
            {
                if (_cachedStitchedShader == null)
                {
                    _cachedStitchedShader = Resources.Load<Shader>("Shaders/StitchedYarn");
                    if (_cachedStitchedShader == null) _cachedStitchedShader = Shader.Find("UntangleCat/StitchedYarn");
                }
                yarnShader = _cachedStitchedShader;
            }
            else
            {
                if (_cachedTwistedShader == null)
                {
                    _cachedTwistedShader = Resources.Load<Shader>("Shaders/TwistedYarn");
                    if (_cachedTwistedShader == null) _cachedTwistedShader = Shader.Find("UntangleCat/TwistedYarn");
                }
                yarnShader = _cachedTwistedShader;
            }

            if (yarnShader != null && yarnShader.isSupported)
            {
                _usingCustomShader = true;
                _yarnMaterial = new Material(yarnShader);

                if (ActiveStyle == YarnRenderStyle.Stitched)
                {
                    _yarnMaterial.SetColor("_YarnColor", Color.Lerp(palette.YarnMain, Color.white, 0.10f));
                    _yarnMaterial.SetColor("_OutlineColor", Color.Lerp(palette.YarnOutline, palette.YarnMain, 0.20f));
                    _yarnMaterial.SetColor("_StitchColor", Color.Lerp(palette.YarnMain, Color.white, 0.72f));
                    _yarnMaterial.SetFloat("_DashFreq", 3.6f);
                }
                else
                {
                    _yarnMaterial.SetColor("_YarnColor", Color.Lerp(palette.YarnMain, Color.white, 0.08f));
                    _yarnMaterial.SetColor("_ShadowColor", Color.Lerp(palette.YarnOutline, new Color(0.16f, 0.07f, 0.14f, 1f), 0.22f));
                    _yarnMaterial.SetColor("_HighlightColor", Color.Lerp(palette.YarnMain, Color.white, 0.72f));
                    _yarnMaterial.SetColor("_OutlineColor", Color.Lerp(palette.YarnOutline, new Color(0.18f, 0.11f, 0.10f, 1f), 0.28f));
                    _yarnMaterial.SetFloat("_TwistFreq", 3.1f);
                }

                _yarnMaterial.SetFloat("_HoverGlow", 0f);
                _yarnMaterial.SetFloat("_Alpha", 1f);
            }
            else
            {
                _usingCustomShader = false;
                _yarnMaterial = new Material(spriteShader);
                _yarnMaterial.mainTexture = SpriteLibrary.YarnTexture;
                _yarnMaterial.color = palette.YarnMain;
            }

            var meshGo = new GameObject("YarnMesh");
            meshGo.transform.SetParent(transform, false);
            _meshFilter = meshGo.AddComponent<MeshFilter>();
            _meshRenderer = meshGo.AddComponent<MeshRenderer>();
            _meshRenderer.sharedMaterial = _yarnMaterial;
            _meshRenderer.sortingOrder = baseSort + 2;
            _meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _meshRenderer.receiveShadows = false;

            _ribbonMesh = new Mesh { name = $"YarnMesh_{data.id}" };
            _ribbonMesh.MarkDynamic();
            _meshFilter.sharedMesh = _ribbonMesh;

            RebuildCurve();
        }

        private void BuildArcLengthLookup()
        {
            _cumArc[0] = 0f;
            Vector2 prev = _data.startPos;
            for (int i = 1; i <= CurveSegments; i++)
            {
                float t = (float)i / CurveSegments;
                Vector2 curr = BezierUtility.Evaluate(_data, t);
                _cumArc[i] = _cumArc[i - 1] + Vector2.Distance(prev, curr);
                prev = curr;
            }
        }

        private float GetArcLengthAt(float t)
        {
            float clamped = Mathf.Clamp01(t);
            float fIdx = clamped * CurveSegments;
            int idx0 = Mathf.Min(CurveSegments - 1, Mathf.FloorToInt(fIdx));
            float frac = fIdx - idx0;
            return Mathf.Lerp(_cumArc[idx0], _cumArc[idx0 + 1], frac);
        }

        private LineRenderer CreateShadowLine(string objName, Material mat, float width, Color color, int sortingOrder)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);

            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.alignment = LineAlignment.TransformZ;
            lr.numCapVertices = 10;
            lr.numCornerVertices = 8;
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
            _hoverTarget = hovered ? 1f : 0f;
        }

        public void SetDimmed(bool dimmed)
        {
            // Keep all yarns 100% solid, sculpted, and vibrant regardless of layer order.
        }

        public void PlayBlockedShake()
        {
            _shakeTimer = 0.40f;
        }

        private void Update()
        {
            if (_usingCustomShader && !Mathf.Approximately(_hoverCurrent, _hoverTarget))
            {
                _hoverCurrent = Mathf.MoveTowards(_hoverCurrent, _hoverTarget, Time.deltaTime * 8f);
                _yarnMaterial.SetFloat("_HoverGlow", _hoverCurrent);
            }

            if (_shakeTimer > 0f)
            {
                _shakeTimer -= Time.deltaTime;
                float progress = Mathf.Clamp01(_shakeTimer / 0.40f);
                float offsetX = Mathf.Sin(Time.time * 72f) * 0.11f * progress;
                float offsetY = Mathf.Cos(Time.time * 90f) * 0.025f * progress;
                transform.localPosition = _baseLocalPos + new Vector3(offsetX, offsetY, 0f);
                if (_shakeTimer <= 0f)
                {
                    transform.localPosition = _baseLocalPos;
                }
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

            int steps = Mathf.Max(8, Mathf.CeilToInt(CurveSegments * span));
            _verts.Clear();
            _uvs.Clear();
            _tris.Clear();
            _shadowPoints.Clear();

            for (int i = 0; i <= steps; i++)
            {
                float frac = (float)i / steps;
                float t = Mathf.Lerp(_tStart, _tEnd, frac);

                Vector2 pos = BezierUtility.Evaluate(_data, t);
                Vector2 tan = BezierUtility.EvaluateTangent(_data, t);
                Vector2 normal = new Vector2(-tan.y, tan.x);
                float arc = GetArcLengthAt(t);

                Vector2 left = pos + normal * HalfWidth;
                Vector2 right = pos - normal * HalfWidth;

                _verts.Add(new Vector3(left.x, left.y, 0f));
                _verts.Add(new Vector3(right.x, right.y, 0f));

                _uvs.Add(new Vector2(arc, 1f));
                _uvs.Add(new Vector2(arc, 0f));

                _shadowPoints.Add(new Vector3(pos.x + ShadowOffsetX, pos.y + ShadowOffsetY, 0f));

                if (i < steps)
                {
                    int b = i * 2;
                    _tris.Add(b);
                    _tris.Add(b + 2);
                    _tris.Add(b + 1);

                    _tris.Add(b + 1);
                    _tris.Add(b + 2);
                    _tris.Add(b + 3);
                }
            }

            _ribbonMesh.Clear();
            _ribbonMesh.SetVertices(_verts);
            _ribbonMesh.SetUVs(0, _uvs);
            _ribbonMesh.SetTriangles(_tris, 0);
            _ribbonMesh.RecalculateBounds();

            _shadowLine.positionCount = _shadowPoints.Count;
            for (int i = 0; i < _shadowPoints.Count; i++)
            {
                _shadowLine.SetPosition(i, _shadowPoints[i]);
            }
        }

        private void OnDestroy()
        {
            if (_ribbonMesh != null) Destroy(_ribbonMesh);
            if (_yarnMaterial != null) Destroy(_yarnMaterial);
            if (_shadowMaterial != null) Destroy(_shadowMaterial);
        }
    }
}
