using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FatLarva.LiveConfig.Samples
{
    internal sealed class LiveConfigGalleryCanvas : VisualElement
    {
        private const int MaxMagazineDots = 60;
        private const int MaxEffectDots = 32;
        private const int GridDivisions = 16;
        private const float RingSweep = 360f;
        private const float GaugeStart = -225f;
        private const float GaugeSweep = 270f;
        private const float ReticleArm = 0.045f;
        private const float ReticleGap = 0.03f;
        private const float TargetRingGap = 0.055f;
        private const float SignalLabelWidth = 25f;
        private const float SignalLabelTop = 64f;

        private static readonly CustomStyleProperty<Color> AccentColor = new("--chart-accent");
        private static readonly CustomStyleProperty<Color> HighlightColor = new("--chart-highlight");
        private static readonly CustomStyleProperty<Color> MutedColor = new("--chart-muted");
        private static readonly CustomStyleProperty<Color> GridColor = new("--chart-grid");
        private static readonly CustomStyleProperty<Color> SurfaceColor = new("--chart-surface");

        private static readonly string[] SignalNames = { "Damage", "Aim", "Reload", "Speed" };

        private readonly VisualElement _signalLabels;
        private Color _accent = new Color32(102, 225, 209, 255);
        private Color _highlight = new Color32(248, 191, 103, 255);
        private Color _muted = new Color32(105, 129, 149, 255);
        private Color _grid = new Color32(35, 55, 72, 255);
        private Color _surface = new Color32(16, 34, 48, 255);

        private BoardMode _mode;
        private Vector2 _aim;
        private float _spread;
        private float _targetRadius;
        private Color _tint;
        private float _health;
        private IReadOnlyList<Vector2> _impacts;
        private int _impactCount;
        private Vector2 _lastImpact;
        private Vector2? _shotOrigin;
        private Vector2? _projectile;
        private float _recoil;
        private int _filled;
        private int _capacity;
        private int _signals;
        private float _value;
        private float _progress;
        private int _effectCount;
        private float _effectPhase;
        private float _effectStrength;
        private bool _isBurst;

        private enum BoardMode
        {
            None,
            Range,
            Dots,
            Signals,
            Dial,
            Motion,
            Effect
        }

        public LiveConfigGalleryCanvas()
        {
            AddToClassList("gallery-canvas");
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(ResolvePaint);

            _signalLabels = new VisualElement { pickingMode = PickingMode.Ignore };
            _signalLabels.style.position = Position.Absolute;
            _signalLabels.style.left = 0f;
            _signalLabels.style.right = 0f;
            _signalLabels.style.top = Length.Percent(SignalLabelTop);
            _signalLabels.style.display = DisplayStyle.None;
            Add(_signalLabels);

            for (int index = 0; index < SignalNames.Length; index++)
            {
                var label = new Label(SignalNames[index]) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("board-signal-label");
                label.style.position = Position.Absolute;
                label.style.left = Length.Percent(SignalLabelWidth * index);
                label.style.width = Length.Percent(SignalLabelWidth);
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
                _signalLabels.Add(label);
            }
        }

        public void SetRange(
            Vector2 aim,
            float spread,
            float targetRadius,
            Color tint,
            float health,
            IReadOnlyList<Vector2> impacts,
            Vector2? shotOrigin,
            Vector2? projectile,
            float recoil
        )
        {
            int impactCount = impacts.Count;
            Vector2 lastImpact = impactCount == 0 ? default : impacts[impactCount - 1];
            if (_mode == BoardMode.Range && _aim == aim && _spread.Equals(spread)
                && _targetRadius.Equals(targetRadius) && _tint.Equals(tint) && _health.Equals(health)
                && ReferenceEquals(_impacts, impacts) && _impactCount == impactCount && _lastImpact == lastImpact
                && _shotOrigin == shotOrigin && _projectile == projectile && _recoil.Equals(recoil))
            {
                return;
            }

            _aim = aim;
            _spread = spread;
            _targetRadius = targetRadius;
            _tint = tint;
            _health = health;
            _impacts = impacts;
            _impactCount = impactCount;
            _lastImpact = lastImpact;
            _shotOrigin = shotOrigin;
            _projectile = projectile;
            _recoil = recoil;
            Repaint(BoardMode.Range);
        }

        public void SetDots(int filled, int capacity)
        {
            if (_mode == BoardMode.Dots && _filled == filled && _capacity == capacity)
            {
                return;
            }

            _filled = filled;
            _capacity = capacity;
            Repaint(BoardMode.Dots);
        }

        public void SetSignals(bool damage, bool aim, bool reload, bool speed)
        {
            int signals = (damage ? 1 : 0) | (aim ? 2 : 0) | (reload ? 4 : 0) | (speed ? 8 : 0);
            if (_mode == BoardMode.Signals && _signals == signals)
            {
                return;
            }

            _signals = signals;
            Repaint(BoardMode.Signals);
        }

        public void SetDial(float value, float spread)
        {
            if (_mode == BoardMode.Dial && _value.Equals(value) && _spread.Equals(spread))
            {
                return;
            }

            _value = value;
            _spread = spread;
            Repaint(BoardMode.Dial);
        }

        public void SetMotion(float progress)
        {
            if (_mode == BoardMode.Motion && _progress.Equals(progress))
            {
                return;
            }

            _progress = progress;
            Repaint(BoardMode.Motion);
        }

        public void SetEffect(int count, float phase, float strength, bool isBurst)
        {
            if (_mode == BoardMode.Effect && _effectCount == count && _effectPhase.Equals(phase)
                && _effectStrength.Equals(strength) && _isBurst == isBurst)
            {
                return;
            }

            _effectCount = count;
            _effectPhase = phase;
            _effectStrength = strength;
            _isBurst = isBurst;
            Repaint(BoardMode.Effect);
        }

        private void Repaint(BoardMode mode)
        {
            if (_mode != mode)
            {
                _mode = mode;
                _signalLabels.style.display = mode == BoardMode.Signals ? DisplayStyle.Flex : DisplayStyle.None;
            }

            MarkDirtyRepaint();
        }

        private void ResolvePaint(CustomStyleResolvedEvent evt)
        {
            _accent = ResolveColor(AccentColor, _accent);
            _highlight = ResolveColor(HighlightColor, _highlight);
            _muted = ResolveColor(MutedColor, _muted);
            _grid = ResolveColor(GridColor, _grid);
            _surface = ResolveColor(SurfaceColor, _surface);
            MarkDirtyRepaint();
        }

        private Color ResolveColor(CustomStyleProperty<Color> property, Color current)
        {
            return customStyle.TryGetValue(property, out var color) ? color : current;
        }

        private void Draw(MeshGenerationContext context)
        {
            Rect rect = contentRect;
            float unit = Mathf.Min(rect.width, rect.height) * 0.5f;
            if (unit < 1f)
            {
                return;
            }

            Painter2D painter = context.painter2D;
            DrawGrid(painter, rect, unit / GridDivisions * 2f);
            switch (_mode)
            {
                case BoardMode.Range:
                    DrawRange(painter, rect.center, unit);
                    break;
                case BoardMode.Dots:
                    DrawDots(painter, rect.center, unit);
                    break;
                case BoardMode.Signals:
                    DrawSignals(painter, rect, unit);
                    break;
                case BoardMode.Dial:
                    DrawDial(painter, rect.center, unit);
                    break;
                case BoardMode.Motion:
                    DrawMotion(painter, rect, unit);
                    break;
                case BoardMode.Effect:
                    DrawEffect(painter, rect.center, unit);
                    break;
            }
        }

        private void DrawGrid(Painter2D painter, Rect rect, float pitch)
        {
            painter.strokeColor = _grid;
            painter.lineWidth = 1f;
            painter.BeginPath();
            Vector2 center = rect.center;
            for (float x = center.x % pitch + rect.xMin; x < rect.xMax; x += pitch)
            {
                painter.MoveTo(new Vector2(x, rect.yMin));
                painter.LineTo(new Vector2(x, rect.yMax));
            }

            for (float y = center.y % pitch + rect.yMin; y < rect.yMax; y += pitch)
            {
                painter.MoveTo(new Vector2(rect.xMin, y));
                painter.LineTo(new Vector2(rect.xMax, y));
            }

            painter.Stroke();
        }

        private void DrawRange(Painter2D painter, Vector2 center, float unit)
        {
            float radius = _targetRadius * unit;
            if (radius > 0f)
            {
                Color targetLine = Color.Lerp(_muted, _tint, 0.72f);
                FillCircle(painter, center, radius, Color.Lerp(_surface, _tint, 0.22f));
                FillCircle(painter, center, radius * 0.45f, Color.Lerp(_surface, _tint, 0.36f));
                StrokeArc(painter, center, radius, 0f, RingSweep, targetLine, 2f);
                StrokeArc(painter, center, radius * 0.7f, 0f, RingSweep, targetLine, 1f);
                StrokeArc(painter, center, radius * 0.45f, 0f, RingSweep, targetLine, 1f);
                FillCircle(painter, center, radius * 0.13f, targetLine);
                DrawProgressRing(painter, center, radius + TargetRingGap * unit, _health, _accent, 3f);
            }

            foreach (Vector2 impact in _impacts)
            {
                Vector2 point = center + impact * unit;
                StrokeArc(painter, point, unit * 0.018f, 0f, RingSweep, _highlight, 1.5f);
            }

            if (_shotOrigin.HasValue && _projectile.HasValue)
            {
                Vector2 point = center + _projectile.Value * unit;
                Line(painter, center + _shotOrigin.Value * unit, point, _accent, 2f);
                FillCircle(painter, point, unit * 0.017f, _highlight);
            }

            Vector2 aim = center + (_aim + Vector2.down * _recoil) * unit;
            float spread = _spread * unit;
            if (spread > 1f)
            {
                StrokeArc(painter, aim, spread, 0f, RingSweep, _accent, 1f);
            }

            float arm = ReticleArm * unit;
            float gap = (ReticleGap + _spread * 0.25f) * unit;
            DrawReticleArm(painter, aim, Vector2.right, gap, arm);
            DrawReticleArm(painter, aim, Vector2.left, gap, arm);
            DrawReticleArm(painter, aim, Vector2.up, gap, arm);
            DrawReticleArm(painter, aim, Vector2.down, gap, arm);
            FillCircle(painter, aim, Mathf.Max(1.5f, unit * 0.009f), _highlight);
        }

        private void DrawReticleArm(Painter2D painter, Vector2 aim, Vector2 direction, float gap, float arm)
        {
            Line(painter, aim + direction * gap, aim + direction * (gap + arm), _accent, 2f);
        }

        private void DrawDots(Painter2D painter, Vector2 center, float unit)
        {
            int dotCount = Mathf.Clamp(_capacity, 0, MaxMagazineDots);
            if (dotCount == 0)
            {
                return;
            }

            int filledDots = Mathf.RoundToInt(dotCount * Mathf.Clamp01((float)_filled / _capacity));
            int columns = Mathf.Min(10, dotCount);
            int rows = (dotCount + columns - 1) / columns;
            float pitch = unit * 0.15f;
            for (int index = 0; index < dotCount; index++)
            {
                int row = index / columns;
                int indexInRow = index % columns;
                int dotsInRow = Mathf.Min(columns, dotCount - row * columns);
                Vector2 point = center + new Vector2(
                    (indexInRow - (dotsInRow - 1) * 0.5f) * pitch,
                    (row - (rows - 1) * 0.5f) * pitch);
                bool isFilled = index < filledDots;
                FillCircle(painter, point, pitch * 0.28f, isFilled ? _accent : _surface);
                StrokeArc(painter, point, pitch * 0.31f, 0f, RingSweep, isFilled ? _accent : _muted, 1f);
            }
        }

        private void DrawSignals(Painter2D painter, Rect rect, float unit)
        {
            float y = rect.yMin + rect.height * 0.49f;
            float pitch = rect.width / SignalNames.Length;
            Vector2 first = new(rect.xMin + pitch * 0.5f, y);
            Vector2 last = new(rect.xMax - pitch * 0.5f, y);
            Line(painter, first, last, _muted, 1f);

            for (int index = 0; index < SignalNames.Length; index++)
            {
                Vector2 point = first + Vector2.right * (pitch * index);
                bool isActive = (_signals & (1 << index)) != 0;
                float radius = Mathf.Min(unit * 0.19f, pitch * 0.33f);
                FillCircle(painter, point, radius, isActive ? Color.Lerp(_surface, _accent, 0.3f) : _surface);
                StrokeArc(painter, point, radius, 0f, RingSweep, isActive ? _accent : _muted, 2f);
                FillCircle(painter, point, radius * 0.32f, isActive ? _highlight : _grid);
            }
        }

        private void DrawDial(Painter2D painter, Vector2 center, float unit)
        {
            float outerRadius = unit * 0.65f;
            float innerRadius = unit * 0.47f;
            StrokeArc(painter, center, outerRadius, GaugeStart, GaugeStart + GaugeSweep, _grid, unit * 0.067f);
            StrokeArc(
                painter,
                center,
                outerRadius,
                GaugeStart,
                GaugeStart + GaugeSweep * Mathf.Clamp01(_value),
                _accent,
                unit * 0.067f);
            StrokeArc(painter, center, innerRadius, GaugeStart, GaugeStart + GaugeSweep, _grid, unit * 0.043f);
            StrokeArc(
                painter,
                center,
                innerRadius,
                GaugeStart,
                GaugeStart + GaugeSweep * Mathf.Clamp01(_spread),
                _highlight,
                unit * 0.043f);
            FillCircle(painter, center, unit * 0.05f, _accent);
        }

        private void DrawMotion(Painter2D painter, Rect rect, float unit)
        {
            Vector2 center = rect.center;
            float halfTrack = rect.width * 0.35f;
            Vector2 first = center - Vector2.right * halfTrack;
            Vector2 last = center + Vector2.right * halfTrack;
            Line(painter, first, last, _muted, 2f);
            const int stations = 8;
            for (int index = 0; index <= stations; index++)
            {
                Vector2 station = Vector2.Lerp(first, last, (float)index / stations);
                FillCircle(painter, station, unit * 0.022f, _muted);
            }

            Vector2 marker = Vector2.Lerp(first, last, Mathf.Clamp01(_progress));
            float radius = unit * 0.105f;
            FillCircle(painter, marker, radius, _surface);
            StrokeArc(painter, marker, radius, 0f, RingSweep, _accent, 3f);
            FillCircle(painter, marker, radius * 0.36f, _highlight);
        }

        private void DrawEffect(Painter2D painter, Vector2 center, float unit)
        {
            StrokeArc(painter, center, unit * 0.23f, 0f, RingSweep, _muted, 1f);
            FillCircle(painter, center, unit * 0.026f, _highlight);
            int count = Mathf.Clamp(_effectCount, 0, MaxEffectDots);
            float strength = Mathf.Clamp01(_effectStrength);
            float phase = Mathf.Clamp01(_effectPhase);
            for (int index = 0; index < count; index++)
            {
                float position = (float)index / count;
                float age = Mathf.Repeat(phase - position, 1f);
                float radius = unit * Mathf.Lerp(0.27f, 0.75f, age * strength);
                if (_isBurst)
                {
                    float angle = position * Mathf.PI * 2f;
                    Vector2 point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                    FillCircle(painter, point, unit * Mathf.Lerp(0.009f, 0.032f, 1f - age), _accent);
                }
                else
                {
                    var ringColor = new Color(_accent.r, _accent.g, _accent.b, (1f - age) * strength);
                    StrokeArc(painter, center, radius, 0f, RingSweep, ringColor, 2f);
                }
            }
        }

        private void DrawProgressRing(
            Painter2D painter,
            Vector2 center,
            float radius,
            float progress,
            Color color,
            float thickness
        )
        {
            StrokeArc(painter, center, radius, 0f, RingSweep, _grid, thickness);
            StrokeArc(painter, center, radius, -90f, -90f + RingSweep * Mathf.Clamp01(progress), color, thickness);
        }

        private static void Line(Painter2D painter, Vector2 from, Vector2 to, Color color, float thickness)
        {
            painter.strokeColor = color;
            painter.lineWidth = thickness;
            painter.BeginPath();
            painter.MoveTo(from);
            painter.LineTo(to);
            painter.Stroke();
        }

        private static void FillCircle(Painter2D painter, Vector2 center, float radius, Color color)
        {
            painter.fillColor = color;
            painter.BeginPath();
            painter.Arc(center, radius, 0f, RingSweep);
            painter.ClosePath();
            painter.Fill();
        }

        private static void StrokeArc(
            Painter2D painter,
            Vector2 center,
            float radius,
            float start,
            float end,
            Color color,
            float thickness
        )
        {
            if (end <= start)
            {
                return;
            }

            painter.strokeColor = color;
            painter.lineWidth = thickness;
            painter.BeginPath();
            painter.Arc(center, radius, start, end);
            painter.Stroke();
        }
    }
}