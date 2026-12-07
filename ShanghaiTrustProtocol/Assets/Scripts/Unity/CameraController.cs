// Camera: FIRST-PERSON in Free Roam (default) or the OVERHEAD map ([O] switches; the Protocol Grid view is always overhead).
// First-person: perspective camera at human eye height (1.6 m) on the ghost walker (STP.Core.Sim.PlayerWalker, which does
// the collision: sidewalks / crossings only, never through buildings, ghost to robots and people). Mouse-look (cursor locked;
// [Esc] frees the cursor, click the view to look again; hold the right mouse button to look while a panel is open);
// W forward, S back, A left, D right, diagonals normalised; arrow keys turn / look without a mouse; walk 4.2 m/s, [Shift] 14 m/s (SimConfig); walk speed and mouse sensitivity in
// Sandbox → Settings. Movement and look are off while the Controls guide is open or a text field has focus.
// Overhead: orthographic top-down map: WASD / arrows or right-drag to pan, wheel to zoom.
// World axes: map on the XY plane (X east, Y north), "up" is −Z (the overhead camera looks along +Z from z = −50).
using System.Linq;
using STP.Core.Sim;
using UnityEngine;

namespace STP.Unity
{
    [RequireComponent(typeof(Camera))]
    public sealed class CameraController : MonoBehaviour
    {
        Camera cam; Vector3 dragFrom; bool dragging;
        float maxSize = 600;   // fully zoomed out: the whole map plus a margin
        public const float MinSize = 4;   // fully zoomed in: ~8 m of street fill the screen height
        public const float EyeHeight = 1.6f;

        public Rect MapRect;   // whole map (m), for the minimap
        public SimulationRunner Runner;
        [System.NonSerialized] public PlayerWalker Player;
        public bool FirstPerson = true;          // Free Roam view: first-person (true) or overhead map (false)
        public float Pitch;                      // radians, + = look up
        public float FieldOfView = 70;
        public bool CursorFree;                  // [Esc]: the player freed the mouse
        public bool InFirstPerson { get; private set; }
        float orthoSize; Vector3 orthoPos; bool applied, appliedFp, appliedOnce, wasGrid, focusPending;
        /// <summary>Protocol Grid widest view: the whole map (with a 3 % margin) inside the square viewport, map proportions kept.</summary>
        public float GridMaxSize => Mathf.Max(MapRect.width, MapRect.height) / 2 * 1.03f;   // the Grid viewport is always square (GridView)

        public void Fit(Simulation sim)
        {
            cam = GetComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = MapRenderer.Ground;   // V6 Free Roam land colour
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
            foreach (var s in sim.Map.Segments.Values) foreach (var p in s.Points) { lo = Vector2.Min(lo, new Vector2(p.X, p.Y)); hi = Vector2.Max(hi, new Vector2(p.X, p.Y)); }
            // everything drawn on the map (streets, mapped buildings, placeholder blocks): the Protocol Grid's full-map view fits all of it
            foreach (var b in sim.Map.Buildings.Concat(sim.Map.Placeholders)) foreach (var p in b.Footprint) { lo = Vector2.Min(lo, new Vector2(p.X, p.Y)); hi = Vector2.Max(hi, new Vector2(p.X, p.Y)); }
            // [UNITY CHANGE] the square map (MapSquare): both views use the same square; the Grid's widest zoom shows all of it
            var sq = sim.Map.Square; if (sq != null) { lo = new Vector2(sq.Min.X, sq.Min.Y); hi = new Vector2(sq.Max.X, sq.Max.Y); }
            MapRect = new Rect(lo, hi - lo);
            var c = (lo + hi) / 2; orthoPos = new Vector3(c.x, c.y, -50);
            orthoSize = Mathf.Max((hi.y - lo.y) / 2, (hi.x - lo.x) / 2 / Mathf.Max(0.5f, cam.aspect)) * 1.1f; maxSize = orthoSize * 1.3f;
            applied = false;
        }

        void Apply(bool fp)
        {
            if (applied && appliedFp == fp) return;
            if (applied && !appliedFp) { orthoPos = transform.position; orthoSize = cam.orthographicSize; }   // remember the overhead view
            appliedOnce |= applied; applied = true; appliedFp = fp; InFirstPerson = fp;
            if (fp)
            {
                cam.orthographic = false; cam.fieldOfView = FieldOfView; cam.nearClipPlane = 0.1f; cam.farClipPlane = 1500;
                cam.backgroundColor = new Color(0.80f, 0.86f, 0.91f);   // sky
                cam.cullingMask |= 1 << Buildings3D.Layer;
            }
            else
            {
                if (Player != null && Runner != null && Runner.View == ViewMode.FreeRoam && appliedOnce) { orthoPos = new Vector3(Player.Pos.X, Player.Pos.Y, -50); if (orthoSize > 200) orthoSize = 45; }   // from first-person: centred on "you"
                cam.orthographic = true; cam.orthographicSize = orthoSize; cam.nearClipPlane = 0.1f; cam.farClipPlane = 200;
                cam.backgroundColor = MapRenderer.Ground; cam.cullingMask &= ~(1 << Buildings3D.Layer);
                transform.position = orthoPos; transform.rotation = Quaternion.identity;
            }
        }

        /// <summary>Cursor locked for mouse-look: first-person, no panel or guide open, not freed with Esc.</summary>
        public bool Looking => InFirstPerson && Cursor.lockState == CursorLockMode.Locked;

        void Update()
        {
            if (cam == null) cam = GetComponent<Camera>();
            bool fp = FirstPerson && Player != null && (Runner == null || Runner.View == ViewMode.FreeRoam);
            Apply(fp);
            bool grid = Runner != null && Runner.View == ViewMode.ProtocolGrid;
            if (grid && !wasGrid && !focusPending && !fp) FullMap();   // the Grid opens on the whole city
            wasGrid = grid; focusPending = false;
            if (fp) FirstPersonUpdate(); else { if (Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; } OverheadUpdate(); }
            if (grid && !fp) ClampGrid();
        }

        void FirstPersonUpdate()
        {
            // [2026-12-06 audit] a running demonstration counts as an open panel: the mouse stays free so Exit / Replay can be
            // clicked straight away (no Esc first); hold the right mouse button to look around, as with the other panels
            bool guide = Hud.GuideOpen, typing = Hud.Typing, panel = Hud.PanelOpen || (Hud.DemoOpen && Runner != null && Runner.Locked);
            // cursor: locked for mouse-look unless the guide / a panel is open or the player pressed Esc
            if (!typing && Input.GetKeyDown(KeyCode.Escape) && !guide) CursorFree = true;
            if (CursorFree && !guide && !panel && Input.GetMouseButtonDown(0) && !Hud.MouseOverUi) CursorFree = false;
            bool lockIt = !guide && !panel && !CursorFree;
            var want = lockIt ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != want) { Cursor.lockState = want; Cursor.visible = !lockIt; }
            if (cam.fieldOfView != FieldOfView) cam.fieldOfView = FieldOfView;

            float sens = Runner != null ? Runner.MouseSensitivity : 2;
            bool look = !guide && !typing && (lockIt || (panel && Input.GetMouseButton(1)));
            if (look)
            {
                float mx = Input.GetAxisRaw("Mouse X"), my = Input.GetAxisRaw("Mouse Y");
                Player.Turn(-mx * sens * 0.035f);   // mouse right = turn right (clockwise: yaw decreases)
                Pitch = Mathf.Clamp(Pitch + my * sens * 0.035f, -1.4f, 1.4f);
            }
            if (!guide && !typing)   // keyboard look (no mouse / accessibility): ← → turn, ↑ ↓ look up / down
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                float turn = (Input.GetKey(KeyCode.LeftArrow) ? 1 : 0) - (Input.GetKey(KeyCode.RightArrow) ? 1 : 0);
                float tilt = (Input.GetKey(KeyCode.UpArrow) ? 1 : 0) - (Input.GetKey(KeyCode.DownArrow) ? 1 : 0);
                if (turn != 0) Player.Turn(turn * 1.8f * dt);
                if (tilt != 0) Pitch = Mathf.Clamp(Pitch + tilt * 1.2f * dt, -1.4f, 1.4f);
            }
            if (Runner != null && Runner.Locked) Player.Status = "STANDING";   // [UNITY CHANGE] demonstration: locked at the observation point (look only)
            else if (!guide && !typing)
            {
                float f = (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0);
                float r = (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0);
                // speeds come from SimConfig every frame (never multiplied into a stored value, so nothing accumulates): walk = 3 ×
                // the original 1.4 m/s, Shift = 10 ×; the Sandbox slider scales both
                var cfg = Runner != null && Runner.Sim != null ? Runner.Sim.Cfg : null; bool run = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                float k = (Runner != null ? Runner.WalkSpeed : 1) * (run && cfg != null ? (float)(cfg.PlayerRunSpeed / cfg.PlayerWalkSpeed) : 1);
                if (f != 0 || r != 0) Player.Move(f, r, Mathf.Min(Time.unscaledDeltaTime, 0.1f), k); else Player.Status = "STANDING";
            }
            var obs = Runner != null && Runner.Locked ? Runner.Obs : null;
            if (obs != null)
            {   // [UNITY CHANGE] demonstration: fixed elevated spectator camera; look around within limits (never away from the scene)
                float dy = Mathf.DeltaAngle(obs.Yaw * Mathf.Rad2Deg, Player.Yaw * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                if (Mathf.Abs(dy) > 1.0f) Player.Yaw = obs.Yaw + Mathf.Sign(dy) * 1.0f;
                Pitch = Mathf.Clamp(Pitch, obs.Pitch - 0.45f, Mathf.Min(0.2f, obs.Pitch + 0.5f));
            }
            // eye: up is −Z; forward from yaw (0 = east, counter-clockwise) and pitch
            float cp = Mathf.Cos(Pitch), yaw = Player.Yaw;
            var fwd = new Vector3(cp * Mathf.Cos(yaw), cp * Mathf.Sin(yaw), -Mathf.Sin(Pitch));
            transform.position = obs != null ? new Vector3(obs.Eye.X, obs.Eye.Y, -obs.Height) : new Vector3(Player.Pos.X, Player.Pos.Y, -EyeHeight);
            transform.rotation = Quaternion.LookRotation(fwd, new Vector3(0, 0, -1));
        }

        /// <summary>Centre the overhead / Grid view on a map point (zoomed in to street level if far out).</summary>
        public void CenterOn(System.Numerics.Vector2 p)
        {
            if (cam == null) cam = GetComponent<Camera>();
            if (applied && !appliedFp) { transform.position = new Vector3(p.X, p.Y, -50); if (cam.orthographicSize > 80) cam.orthographicSize = 40; }
            else { orthoPos = new Vector3(p.X, p.Y, -50); if (orthoSize > 80) orthoSize = 40; }
            focusPending = true;
        }

        /// <summary>Protocol Grid: the complete map, centred (the widest zoom).</summary>
        public void FullMap()
        {
            if (cam == null) cam = GetComponent<Camera>();
            var c = MapRect.center; transform.position = new Vector3(c.x, c.y, -50); cam.orthographicSize = GridMaxSize;
        }

        /// <summary>Protocol Grid limits: never zoomed out past the full map, never panned beyond its edges (the shorter side is
        /// centred when the view is wider than the map).</summary>
        void ClampGrid()
        {
            float mx = GridMaxSize; if (cam.orthographicSize > mx) cam.orthographicSize = mx;
            float hh = cam.orthographicSize, hw = hh; var p = transform.position;   // square viewport
            float x0 = MapRect.xMin + hw, x1 = MapRect.xMax - hw, y0 = MapRect.yMin + hh, y1 = MapRect.yMax - hh;
            p.x = x0 <= x1 ? Mathf.Clamp(p.x, x0, x1) : MapRect.center.x; p.y = y0 <= y1 ? Mathf.Clamp(p.y, y0, y1) : MapRect.center.y;
            transform.position = p;
        }

        void OverheadUpdate()
        {
            if (Hud.Typing || Hud.GuideOpen) return;
            float k = cam.orthographicSize * Time.unscaledDeltaTime;
            var ctl = Runner != null && Runner.Sim != null && Runner.View == ViewMode.ProtocolGrid ? Runner.Sim.Operator.Controlled : null;
            if (ctl != null) { var gk = Runner.Sim.Grid.Robots.ContainsKey(ctl.Id) ? Runner.Sim.Grid.Robots[ctl.Id].LastPos : ctl.Pos; transform.position = new Vector3(gk.X, gk.Y, -50); k = 0; }   // follow the robot you drive (Grid-reported position); keys drive it
            var mv = new Vector3((Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1 : 0) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1 : 0),
                                 (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1 : 0) - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1 : 0), 0);
            if (Runner == null || !Runner.Locked) transform.position += mv * k;   // no keyboard pan during a demonstration
            // Zoom = the orthographic size only: everything is drawn in metres, so it all scales together. The point under the mouse stays fixed.
            float wheel = Hud.MouseOverUi || GridView.OverPanel ? 0 : Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f)
            {
                var before = cam.ScreenToWorldPoint(Input.mousePosition);
                cam.orthographicSize = Mathf.Clamp(cam.orthographicSize * Mathf.Pow(0.88f, wheel), MinSize, maxSize);
                var after = cam.ScreenToWorldPoint(Input.mousePosition); transform.position += new Vector3(before.x - after.x, before.y - after.y, 0);
            }
            if (Input.GetMouseButtonDown(1) && !Hud.MouseOverUi && !GridView.OverPanel) { dragging = true; dragFrom = cam.ScreenToWorldPoint(Input.mousePosition); }
            if (Input.GetMouseButtonUp(1)) dragging = false;
            if (dragging) { var now = cam.ScreenToWorldPoint(Input.mousePosition); transform.position += dragFrom - now; }
        }
    }
}
