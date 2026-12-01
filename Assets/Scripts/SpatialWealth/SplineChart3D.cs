using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SpatialWealth
{
    /// <summary>
    /// Procedural 3D Catmull-Rom spline performance chart that expands cleanly when an asset node is selected.
    /// </summary>
    public class SplineChart3D : MonoBehaviour
    {
        private const float ChartWidth = 1.42f;
        private const float ChartHeight = 0.86f;
        private const int SamplesPerSegment = 10;

        private LineRenderer _splineLine;
        private MeshFilter _curtainMeshFilter;
        private MeshRenderer _curtainRenderer;
        private LineRenderer _frameLine;
        private readonly List<GameObject> _pointMarkers = new();
        private readonly List<TextMeshProUGUI> _xLabels = new();
        private TextMeshProUGUI _headerText;
        private TextMeshProUGUI _minLabel;
        private TextMeshProUGUI _maxLabel;
        private TextMeshProUGUI _endValueLabel;
        private Material _lineMat;
        private Material _curtainMat;
        private Coroutine _expandRoutine;

        private void Awake()
        {
            BuildChartRig();
        }

        public void ShowAssetHistory(AssetClassData asset, string[] monthNames, TimeframeRange timeframe)
        {
            if (asset == null || asset.history == null || asset.history.Length < 2) return;

            int count = Mathf.Clamp((int)timeframe, 2, asset.history.Length);
            int startIndex = asset.history.Length - count;
            var values = new float[count];
            var labels = new string[count];

            float minVal = float.MaxValue;
            float maxVal = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                values[i] = asset.history[startIndex + i];
                labels[i] = (monthNames != null && startIndex + i < monthNames.Length)
                    ? monthNames[startIndex + i]
                    : $"M{i + 1}";
                if (values[i] < minVal) minVal = values[i];
                if (values[i] > maxVal) maxVal = values[i];
            }

            float pad = Mathf.Max(500f, (maxVal - minVal) * 0.14f);
            float yMin = minVal - pad;
            float yMax = maxVal + pad;

            var controlPoints = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                float nx = count > 1 ? (float)i / (count - 1) : 0f;
                float ny = Mathf.InverseLerp(yMin, yMax, values[i]);
                float zCurve = -Mathf.Sin(nx * Mathf.PI) * 0.08f; // Gentle ergonomic VR arc
                controlPoints[i] = new Vector3((nx - 0.5f) * ChartWidth, ny * ChartHeight, zCurve);
            }

            var smoothPts = BuildCatmullRom(controlPoints, SamplesPerSegment);
            ApplyCurveGeometry(smoothPts, controlPoints, asset, values, labels, yMin, yMax, timeframe);

            if (_expandRoutine != null) StopCoroutine(_expandRoutine);
            _expandRoutine = StartCoroutine(AnimateExpansion());
        }

        private void ApplyCurveGeometry(
            List<Vector3> smoothPts,
            Vector3[] controlPoints,
            AssetClassData asset,
            float[] values,
            string[] labels,
            float yMin,
            float yMax,
            TimeframeRange timeframe)
        {
            Color accent = Palette.Hex(asset.accentHex);
            Color trendColor = values[values.Length - 1] >= values[0] ? Palette.GainEmerald : Palette.LossCoral;
            Color curveColor = Color.Lerp(accent, trendColor, 0.45f);

            _lineMat.color = curveColor;
            _splineLine.startColor = accent;
            _splineLine.endColor = curveColor;
            _splineLine.positionCount = smoothPts.Count;
            _splineLine.SetPositions(smoothPts.ToArray());

            BuildCurtainMesh(smoothPts, curveColor);
            UpdateMarkers(controlPoints, curveColor);
            UpdateLabels(asset, values, labels, yMin, yMax, timeframe, curveColor);
        }

        private void BuildCurtainMesh(List<Vector3> pts, Color curveColor)
        {
            int n = pts.Count;
            if (n < 2) return;

            var verts = new Vector3[n * 2];
            var colors = new Color[n * 2];
            var tris = new int[(n - 1) * 6];

            Color topCol = new Color(curveColor.r, curveColor.g, curveColor.b, 0.34f);
            Color botCol = new Color(curveColor.r, curveColor.g, curveColor.b, 0.02f);

            for (int i = 0; i < n; i++)
            {
                verts[i * 2] = pts[i];
                verts[i * 2 + 1] = new Vector3(pts[i].x, 0f, pts[i].z);
                colors[i * 2] = topCol;
                colors[i * 2 + 1] = botCol;

                if (i < n - 1)
                {
                    int b = i * 6;
                    int v = i * 2;
                    tris[b + 0] = v;
                    tris[b + 1] = v + 2;
                    tris[b + 2] = v + 1;
                    tris[b + 3] = v + 1;
                    tris[b + 4] = v + 2;
                    tris[b + 5] = v + 3;
                }
            }

            var mesh = _curtainMeshFilter.sharedMesh;
            if (mesh == null)
            {
                mesh = new Mesh { name = "SplineCurtain" };
                _curtainMeshFilter.sharedMesh = mesh;
            }
            mesh.Clear();
            mesh.vertices = verts;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        private void UpdateMarkers(Vector3[] controlPoints, Color curveColor)
        {
            while (_pointMarkers.Count < controlPoints.Length)
            {
                var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dot.name = $"NodePoint_{_pointMarkers.Count}";
                dot.transform.SetParent(transform, false);
                var col = dot.GetComponent<Collider>();
                if (col != null) Destroy(col);
                var mr = dot.GetComponent<MeshRenderer>();
                var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                mat.color = Palette.TextPrimary;
                mr.sharedMaterial = mat;
                _pointMarkers.Add(dot);
            }

            for (int i = 0; i < _pointMarkers.Count; i++)
            {
                bool active = i < controlPoints.Length;
                _pointMarkers[i].SetActive(active);
                if (!active) continue;
                _pointMarkers[i].transform.localPosition = controlPoints[i];
                bool isLast = i == controlPoints.Length - 1;
                _pointMarkers[i].transform.localScale = Vector3.one * (isLast ? 0.036f : 0.022f);
                _pointMarkers[i].GetComponent<MeshRenderer>().sharedMaterial.color = isLast ? Palette.TextPrimary : curveColor;
            }
        }

        private void UpdateLabels(
            AssetClassData asset,
            float[] values,
            string[] labels,
            float yMin,
            float yMax,
            TimeframeRange timeframe,
            Color curveColor)
        {
            string rangeTag = timeframe switch
            {
                TimeframeRange.ThreeMonths => "3M",
                TimeframeRange.SixMonths => "6M",
                _ => "1Y"
            };
            float first = values[0];
            float last = values[values.Length - 1];
            float periodPct = first > 0.01f ? ((last - first) / first) * 100f : 0f;
            string sign = periodPct >= 0f ? "+" : "";

            _headerText.text = $"{asset.name.ToUpperInvariant()}  ·  {rangeTag} PERFORMANCE  ({sign}{periodPct:0.0}%)";
            _headerText.color = Palette.TextPrimary;
            _maxLabel.text = $"${yMax:N0}";
            _minLabel.text = $"${yMin:N0}";
            _endValueLabel.text = $"NOW ${last:N0}";
            _endValueLabel.color = curveColor;

            // Show up to 4 evenly spaced month ticks
            int tickCount = Mathf.Min(4, labels.Length);
            for (int i = 0; i < _xLabels.Count; i++)
            {
                bool show = i < tickCount;
                _xLabels[i].gameObject.SetActive(show);
                if (!show) continue;
                int idx = tickCount > 1 ? Mathf.RoundToInt(i * (labels.Length - 1f) / (tickCount - 1f)) : 0;
                _xLabels[i].text = labels[idx];
            }
        }

        private IEnumerator AnimateExpansion()
        {
            Vector3 startScale = new Vector3(0.85f, 0.08f, 0.85f);
            Vector3 endScale = Vector3.one;
            yield return Ease.Tween(0.42f, t =>
            {
                transform.localScale = Vector3.LerpUnclamped(startScale, endScale, t);
            }, Ease.OutBack);
        }

        private static List<Vector3> BuildCatmullRom(Vector3[] pts, int samplesPerSeg)
        {
            var result = new List<Vector3>(pts.Length * samplesPerSeg);
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Vector3 p0 = pts[Mathf.Max(0, i - 1)];
                Vector3 p1 = pts[i];
                Vector3 p2 = pts[i + 1];
                Vector3 p3 = pts[Mathf.Min(pts.Length - 1, i + 2)];

                for (int s = 0; s < samplesPerSeg; s++)
                {
                    float t = s / (float)samplesPerSeg;
                    result.Add(CatmullRom(p0, p1, p2, p3, t));
                }
            }
            result.Add(pts[pts.Length - 1]);
            return result;
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (
                (2f * p1) +
                (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3
            );
        }

        private void BuildChartRig()
        {
            // Base grid frame
            var frameGo = new GameObject("AxisFrame");
            frameGo.transform.SetParent(transform, false);
            _frameLine = frameGo.AddComponent<LineRenderer>();
            _frameLine.useWorldSpace = false;
            _frameLine.widthMultiplier = 0.005f;
            var frameMat = new Material(Shader.Find("Sprites/Default"));
            frameMat.color = new Color(Palette.HoloBorder.r, Palette.HoloBorder.g, Palette.HoloBorder.b, 0.75f);
            _frameLine.sharedMaterial = frameMat;
            float hw = ChartWidth * 0.52f;
            _frameLine.positionCount = 4;
            _frameLine.SetPositions(new[]
            {
                new Vector3(-hw, ChartHeight, 0f),
                new Vector3(-hw, 0f, 0f),
                new Vector3(hw, 0f, 0f),
                new Vector3(hw, ChartHeight, 0f)
            });

            // 3D Spline Line
            var lineGo = new GameObject("SplineLine");
            lineGo.transform.SetParent(transform, false);
            _splineLine = lineGo.AddComponent<LineRenderer>();
            _splineLine.useWorldSpace = false;
            _splineLine.widthMultiplier = 0.016f;
            _splineLine.numCapVertices = 4;
            _splineLine.numCornerVertices = 4;
            _lineMat = new Material(Shader.Find("Sprites/Default"));
            _splineLine.sharedMaterial = _lineMat;

            // Translucent Curtain Mesh
            var curtainGo = new GameObject("SplineCurtain");
            curtainGo.transform.SetParent(transform, false);
            _curtainMeshFilter = curtainGo.AddComponent<MeshFilter>();
            _curtainRenderer = curtainGo.AddComponent<MeshRenderer>();
            _curtainMat = new Material(Shader.Find("Sprites/Default"));
            _curtainRenderer.sharedMaterial = _curtainMat;

            // Spatial Labels Canvas
            var canvasGo = new GameObject("ChartLabelsCanvas");
            canvasGo.transform.SetParent(transform, false);
            canvasGo.transform.localPosition = new Vector3(0f, ChartHeight * 0.5f, 0.02f);
            canvasGo.transform.localScale = Vector3.one * 0.00105f;
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = canvas.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(1460f, 960f);

            var bgImg = new GameObject("PanelBg").AddComponent<Image>();
            bgImg.transform.SetParent(canvasGo.transform, false);
            var bgRt = bgImg.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = new Vector2(-20f, -20f);
            bgRt.offsetMax = new Vector2(20f, 20f);
            bgImg.color = new Color(Palette.HoloGlass.r, Palette.HoloGlass.g, Palette.HoloGlass.b, 0.68f);
            bgImg.raycastTarget = false;

            _headerText = MakeChartLabel(canvasGo.transform, "Header", new Vector2(0f, 435f), new Vector2(1380f, 64f), 42f, TextAlignmentOptions.Center, Palette.TextPrimary);
            _maxLabel = MakeChartLabel(canvasGo.transform, "MaxY", new Vector2(-600f, 360f), new Vector2(280f, 48f), 28f, TextAlignmentOptions.Left, Palette.TextMuted);
            _minLabel = MakeChartLabel(canvasGo.transform, "MinY", new Vector2(-600f, -355f), new Vector2(280f, 48f), 28f, TextAlignmentOptions.Left, Palette.TextMuted);
            _endValueLabel = MakeChartLabel(canvasGo.transform, "EndVal", new Vector2(520f, 360f), new Vector2(380f, 54f), 34f, TextAlignmentOptions.Right, Palette.PrimaryCyan);

            for (int i = 0; i < 4; i++)
            {
                float x = Mathf.Lerp(-580f, 580f, i / 3f);
                _xLabels.Add(MakeChartLabel(canvasGo.transform, $"XTick_{i}", new Vector2(x, -425f), new Vector2(180f, 44f), 28f, TextAlignmentOptions.Center, Palette.TextMuted));
            }
        }

        private static TextMeshProUGUI MakeChartLabel(Transform parent, string name, Vector2 anchoredPos, Vector2 size, float fontSize, TextAlignmentOptions align, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = align;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }
    }
}
