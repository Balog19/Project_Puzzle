using System;
using UnityEngine;
using Puzzle.Core;

namespace Puzzle.Player
{
    /// <summary>Tuning for <see cref="CameraController"/>, edited on the PlayerController.</summary>
    [Serializable]
    public class CameraSettings
    {
        [Tooltip("Pan speed in world units per second at the starting zoom.")]
        [Min(0f)] public float moveSpeed = 10f;
        [Tooltip("Pan slower when zoomed in and faster when zoomed out, so it feels the same at any zoom.")]
        public bool scaleSpeedWithZoom = true;
        [Tooltip("Zoom change per scroll notch.")]
        [Min(0.01f)] public float zoomStep = 1f;
        [Tooltip("Closest zoom (orthographic size, or distance to the ground for perspective).")]
        [Min(0.01f)] public float minZoom = 2f;
        [Tooltip("Farthest zoom. Lowered automatically if it would show past the edge of the scenery.")]
        [Min(0.01f)] public float maxZoom = 30f;
        [Tooltip("How quickly zoom eases toward its target. 0 = instant.")]
        [Min(0f)] public float zoomSmoothing = 12f;

        [Header("Limits")]
        [Tooltip("How far (world units) the point you look at may go past the edge of the playable map.")]
        [Min(0f)] public float boundsPadding = 4f;
        [Tooltip("Orthographic only: how far back the camera sits from what it looks at. Zoom doesn't depend on it; " +
                 "it just has to be far enough that nothing on screen ends up behind the camera (which would get cut off).")]
        [Min(1f)] public float orthographicDistance = 200f;
    }

    /// <summary>
    /// Pans the camera across the ground and zooms it (like a camera pawn's movement component).
    /// Owned by PlayerController, which feeds it input every frame.
    ///
    /// Works around a <b>focus point</b> on the ground (what the middle of the screen looks at):
    /// - Panning moves the focus, kept inside the playable map (plus <see cref="CameraSettings.boundsPadding"/>).
    /// - Orthographic cameras zoom by orthographicSize and sit far back along their view direction, so
    ///   zooming out never puts ground behind the camera. Perspective cameras zoom by distance to the focus.
    /// - With scenery bounds set, zoom-out is capped so the view never reaches past the scenery's edge.
    /// </summary>
    public class CameraController
    {
        private readonly Camera _camera;
        private readonly CameraSettings _settings;
        private readonly float _startZoom;
        private float _targetZoom;
        private float _orthoDistance;

        private Vector3 _focus;
        private float _groundY;
        private Rect? _playBounds;   // XZ rect the focus must stay in
        private Rect? _worldBounds;  // XZ rect the view must stay in (scenery edge)

        public CameraController(Camera camera, CameraSettings settings)
        {
            _camera = camera;
            _settings = settings;
            _focus = GroundPointAhead(0f);

            _targetZoom = Mathf.Clamp(GetZoom(), settings.minZoom, settings.maxZoom);
            _startZoom = _targetZoom;
        }

        /// <summary>The ground point at the centre of the screen.</summary>
        public Vector3 Focus => _focus;

        /// <summary>The largest zoom allowed right now (settings max, lowered to keep the scenery edge off screen).</summary>
        public float MaxZoom
        {
            get
            {
                float max = _settings.maxZoom;
                if (_camera.orthographic && _worldBounds.HasValue && _playBounds.HasValue)
                {
                    Vector2 extent = GroundExtentPerZoom();
                    Rect play = Expand(_playBounds.Value, _settings.boundsPadding);
                    Rect world = _worldBounds.Value;
                    float marginX = Mathf.Min(play.xMin - world.xMin, world.xMax - play.xMax);
                    float marginZ = Mathf.Min(play.yMin - world.yMin, world.yMax - play.yMax);
                    if (extent.x > 0f) max = Mathf.Min(max, marginX / extent.x);
                    if (extent.y > 0f) max = Mathf.Min(max, marginZ / extent.y);
                }
                return Mathf.Max(_settings.minZoom, max);
            }
        }

        /// <summary>
        /// Limits the camera: the focus stays inside <paramref name="playable"/> (plus padding), and if
        /// <paramref name="scenery"/> is given, zoom-out is capped so the view stays inside it. Both are XZ rects.
        /// </summary>
        public void SetBounds(Rect playable, Rect? scenery, float groundY)
        {
            _playBounds = playable;
            _worldBounds = scenery;
            _groundY = groundY;
            _focus = GroundPointAhead(groundY);
            _targetZoom = Mathf.Clamp(_targetZoom, _settings.minZoom, MaxZoom);
            Apply(GetZoom());
        }

        /// <param name="move">Pan input, -1..1 on each axis (x = right, y = forward).</param>
        /// <param name="scroll">Scroll input; only its sign is used, since raw values differ by platform.</param>
        /// <param name="deltaTime">Frame time (unscaled, so the camera still moves while the game is paused).</param>
        public void Update(Vector2 move, float scroll, float deltaTime)
        {
            Pan(move, deltaTime);
            Zoom(scroll, deltaTime);
        }

        // ---------- Pan ----------

        private void Pan(Vector2 move, float deltaTime)
        {
            if (move == Vector2.zero) return;
            move = Vector2.ClampMagnitude(move, 1f);

            // Move relative to where the camera faces, flattened onto the ground.
            Transform view = _camera.transform;
            Vector3 forward = Vector3.ProjectOnPlane(view.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f) forward = view.up; // looking straight down
            forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);

            float speed = _settings.moveSpeed;
            if (_settings.scaleSpeedWithZoom) speed *= GetZoom() / _startZoom;

            _focus += (forward * move.y + right * move.x) * (speed * deltaTime);
        }

        // ---------- Zoom ----------

        private void Zoom(float scroll, float deltaTime)
        {
            float max = MaxZoom;
            if (scroll != 0f) _targetZoom -= Mathf.Sign(scroll) * _settings.zoomStep * GameSettings.ZoomSensitivity;            _targetZoom = Mathf.Clamp(_targetZoom, _settings.minZoom, max);

            float next = _settings.zoomSmoothing <= 0f
                ? _targetZoom
                : Mathf.Lerp(GetZoom(), _targetZoom, 1f - Mathf.Exp(-_settings.zoomSmoothing * deltaTime));

            Apply(next);
        }

        private float GetZoom()
        {
            if (_camera.orthographic) return _camera.orthographicSize;
            return Vector3.Distance(_camera.transform.position, _focus);
        }

        // ---------- Placement ----------

        // Puts the camera at the clamped focus with the given zoom.
        private void Apply(float zoom)
        {
            if (_playBounds.HasValue)
            {
                Rect play = Expand(_playBounds.Value, _settings.boundsPadding);
                _focus.x = Mathf.Clamp(_focus.x, play.xMin, play.xMax);
                _focus.z = Mathf.Clamp(_focus.z, play.yMin, play.yMax);
            }
            _focus.y = _groundY;

            Transform view = _camera.transform;
            if (_camera.orthographic)
            {
                _camera.orthographicSize = zoom;
                _orthoDistance = _settings.orthographicDistance;
                view.position = _focus - view.forward * _orthoDistance;
                _camera.nearClipPlane = 0.3f;
                _camera.farClipPlane = Mathf.Max(_camera.farClipPlane, _orthoDistance * 2f + 100f);
            }
            else
            {
                view.position = _focus - view.forward * zoom;
            }
        }

        /// <summary>Where the camera's centre ray hits the ground plane at height <paramref name="groundY"/>.</summary>
        private Vector3 GroundPointAhead(float groundY)
        {
            Transform view = _camera.transform;
            var plane = new Plane(Vector3.up, new Vector3(0f, groundY, 0f));
            var ray = new Ray(view.position, view.forward);
            if (plane.Raycast(ray, out float distance)) return ray.GetPoint(distance);

            // Looking at or above the horizon: use the point straight below instead.
            return new Vector3(view.position.x, groundY, view.position.z);
        }

        /// <summary>
        /// Orthographic only: how far the screen corners reach across the ground (X and Z) from the focus,
        /// per unit of orthographicSize. Used to cap zoom so the view stays within the scenery.
        /// </summary>
        private Vector2 GroundExtentPerZoom()
        {
            Transform view = _camera.transform;
            float down = -view.forward.y;
            if (down < 0.01f) return Vector2.zero;

            float maxX = 0f, maxZ = 0f;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            {
                // A screen corner at zoom 1, slid along the view direction down to the ground.
                Vector3 offset = view.right * (sx * _camera.aspect) + view.up * sy;
                Vector3 onGround = offset + view.forward * (offset.y / down);
                maxX = Mathf.Max(maxX, Mathf.Abs(onGround.x));
                maxZ = Mathf.Max(maxZ, Mathf.Abs(onGround.z));
            }
            return new Vector2(maxX, maxZ);
        }

        private static Rect Expand(Rect rect, float amount) =>
            new Rect(rect.xMin - amount, rect.yMin - amount, rect.width + amount * 2f, rect.height + amount * 2f);
    }
}
