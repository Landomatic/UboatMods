// SPDX-License-Identifier: CC-BY-NC-4.0
// Copyright (c) 2026 Landomatic.
using HarmonyLib;
using UBOAT.Game.UI;
using UBOAT.Game.UI.Notifications;
using UnityEngine.EventSystems;
using UnityEngine;
using UnityEngine.UI;

namespace WorldWarRadio
{
    public sealed class RadarContactIndicator : MaskableGraphic, IPointerEnterHandler, IPointerExitHandler
    {
        private static RadarContactIndicator current;
        private static float nextLookup;

        private FloatingTooltip tooltipPrefab;
        private ITooltip tooltip;
        private int contactCount;

        internal static void Show(int count)
        {
            if (current == null)
            {
                if (count <= 0 || Time.unscaledTime < nextLookup) return;
                nextLookup = Time.unscaledTime + 1f;
                var list = Object.FindObjectOfType<NotificationsList>();
                if (list == null) return;
                var sample = list.GetComponentInChildren<Notification>(true);
                var tile = new GameObject("WWR Radar Signal Detected", typeof(RectTransform),
                    typeof(CanvasRenderer), typeof(RadarContactIndicator), typeof(LayoutElement));
                tile.transform.SetParent(sample != null ? sample.transform.parent : list.transform, false);
                current = tile.GetComponent<RadarContactIndicator>();
                current.raycastTarget = true;
                var field = AccessTools.Field(typeof(Notification), "tooltipPrefab");
                foreach (var notification in list.GetComponentsInChildren<Notification>(true))
                {
                    current.tooltipPrefab = field?.GetValue(notification) as FloatingTooltip;
                    if (current.tooltipPrefab != null) break;
                }
                var sampleRect = sample == null ? null : sample.transform as RectTransform;
                Vector2 size = sampleRect == null ? Vector2.zero : sampleRect.rect.size;
                if (size.x <= 0 || size.y <= 0) size = new Vector2(40f, 40f);
                var layout = tile.GetComponent<LayoutElement>();
                layout.preferredWidth = size.x;
                layout.preferredHeight = size.y;
                current.rectTransform.sizeDelta = size;
                current.RefreshStack();
            }
            current.contactCount = count;
            bool receiving = count > 0;
            if (current.gameObject.activeSelf != receiving)
            {
                current.gameObject.SetActive(receiving);
                if (receiving) current.RefreshStack();
            }
        }

        private void RefreshStack()
        {
            var parent = rectTransform.parent as RectTransform;
            if (parent == null || !parent.gameObject.activeInHierarchy) return;
            var layout = parent.GetComponent<LayoutGroup>();
            if (layout != null && layout.enabled)
            {
                layout.enabled = false;
                layout.enabled = true;
            }
            LayoutRebuilder.MarkLayoutForRebuild(parent);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (tooltipPrefab == null || tooltip != null || contactCount <= 0) return;
            tooltip = tooltipPrefab.Open(rectTransform, GetTooltipText(), new Vector3(TooltipOffset(), 29, 0),
                Vector2.zero, GetTooltipText, 1f, 212f);
        }

        private float TooltipOffset()
        {
            // Native notifications use -62. Only reserve a second column when
            // the radar tile has wrapped or a visible neighbor actually occupies it.
            var rect = rectTransform;
            float width = rect.rect.width;
            float pixels = Mathf.Abs(rect.lossyScale.x) * width;
            if (pixels < 1f) return -62f;
            float center = rect.TransformPoint(rect.rect.center).x;
            if (Screen.width - center > 1.25f * pixels) return -62f - width;
            var stack = rect.parent;
            for (int i = 0; i < stack.childCount; i++)
            {
                var tile = stack.GetChild(i) as RectTransform;
                if (tile == null || tile == rect || !tile.gameObject.activeInHierarchy ||
                    tile.GetComponent<Notification>() == null) continue;
                float delta = (center - tile.TransformPoint(tile.rect.center).x) / pixels;
                if (delta < .75f || delta > 1.25f) continue;
                var icon = tile.GetComponentInChildren<Image>();
                if (icon != null && icon.isActiveAndEnabled && !icon.canvasRenderer.cull &&
                    icon.canvasRenderer.GetInheritedAlpha() > .01f) return -62f - width;
            }
            return -62f;
        }

        private string GetTooltipText()
        {
            return RadarDetectorAudio.Tooltip();
        }

        public void OnPointerExit(PointerEventData eventData) { CloseTooltip(); }

        protected override void OnDisable()
        {
            CloseTooltip();
            base.OnDisable();
            RefreshStack();
        }

        private void CloseTooltip()
        {
            if (tooltip == null) return;
            tooltip.Close();
            tooltip = null;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect bounds = GetPixelAdjustedRect();
            float unit = Mathf.Min(bounds.width, bounds.height) / 40f;
            Vector2 center = bounds.center;
            // Muted HUD tile with a dark receiver silhouette and shallow bevel.
            Color32 signal = new Color32(15, 18, 20, 255);
            Quad(mesh, center, unit, -20, -20, 20, 20, new Color32(44, 49, 52, 255));
            Quad(mesh, center, unit, -19, -19, 19, 19, new Color32(69, 94, 106, 255));
            Quad(mesh, center, unit, -19, 18, 19, 19, new Color32(96, 116, 124, 255));
            var edge = new Color32(signal.r, signal.g, signal.b, 0);
            Quad(mesh, center, unit, -1, -9, 1, 5, signal);
            foreach (int direction in new[] { -1, 1 })
            {
                Vector2 a = center + new Vector2(direction, -9) * unit;
                Vector2 b = center + new Vector2(direction, 5) * unit;
                Vector2 shift = Vector2.right * (direction * unit);
                Face(mesh, a, b, b + shift, a + shift, signal, edge);
            }
            Quad(mesh, center, unit, -2.4f, 2, 2.4f, 6, signal);
            Quad(mesh, center, unit, -5.5f, -11, 5.5f, -8.5f, signal);
            for (int side = -1; side <= 1; side += 2)
            {
                DrawArc(mesh, center, unit, side, 6, signal);
                DrawArc(mesh, center, unit, side, 10.5f, signal);
            }
        }

        private static void DrawArc(VertexHelper mesh, Vector2 center, float unit, int side, float radius, Color32 color)
        {
            for (int i = 0; i < 16; i++)
            {
                float a = (-52f + i * 6.5f) * Mathf.Deg2Rad;
                float b = a + 6.5f * Mathf.Deg2Rad;
                Vector2 origin = center + Vector2.up * (4 * unit);
                Vector2 first = new Vector2(side * Mathf.Cos(a), Mathf.Sin(a)) * unit;
                Vector2 last = new Vector2(side * Mathf.Cos(b), Mathf.Sin(b)) * unit;
                var edge = new Color32(color.r, color.g, color.b, 0);
                float inner = radius + 0.5f, outer = radius + 1.6f;
                Face(mesh, origin + first * (inner - 1), origin + last * (inner - 1),
                    origin + last * inner, origin + first * inner, edge, color);
                Face(mesh, origin + first * inner, origin + last * inner,
                    origin + last * outer, origin + first * outer, color);
                Face(mesh, origin + first * outer, origin + last * outer,
                    origin + last * (outer + 1), origin + first * (outer + 1), color, edge);
            }
        }

        private static void Quad(VertexHelper mesh, Vector2 center, float unit, float l, float b,
            float r, float t, Color32 color)
        {
            Face(mesh, center + new Vector2(l, b) * unit, center + new Vector2(l, t) * unit,
                center + new Vector2(r, t) * unit, center + new Vector2(r, b) * unit, color);
        }

        private static void Face(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 color, Color32? far = null)
        {
            int index = mesh.currentVertCount;
            mesh.AddVert(a, color, Vector2.zero);
            mesh.AddVert(b, color, Vector2.zero);
            mesh.AddVert(c, far ?? color, Vector2.zero);
            mesh.AddVert(d, far ?? color, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
            mesh.AddTriangle(index, index + 2, index + 3);
        }
    }
}
