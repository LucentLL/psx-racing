using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (physics-1225) "r3 solids": what the wall rule could break. Rail ends met nose on, posts, inner corners, an alley, a
    /// curved rail of straight panels, panels that stand a little out of line, backing into a wall, driving off along a wall
    /// it leans on, coming down on a barrier or a roof. OLD against NEW.
    /// </summary>
    public partial class CurbFlipRunner
    {
        GameObject Block(string name, Vector3 mid, Vector3 size, float yaw)
        {
            var g = new GameObject(name) { layer = 9 }; g.transform.SetPositionAndRotation(mid, Quaternion.Euler(0f, yaw, 0f));
            var b = g.AddComponent<BoxCollider>(); b.size = size; b.sharedMaterial = wallPhys; made.Add(g); return g;
        }

        IEnumerator R3Solids()
        {
            Physics.IgnoreLayerCollision(2, 2, true);
            void Floor(float X, float z0 = -80f, float z1 = 320f) => Sheet("Roads", new[] { X - 30f, X - 10f, X, X + 10f, X + 30f }, z0, z1, 4f, (x, z) => 0f, 8, slide);
            CurbFlipProbe Put(string what, float X, float mph, float yaw, float dx, int k, System.Action<CarController, float> hands = null, float back = 20f)
            {
                var p = Car("solids", new Vector3(X + dx, 0f, -back - k * 0.11f), yaw, mph * Mph, (k & 2) != 0, (k & 1) == 0 ? 0.22f : 0.14f, q => 0f);
                jobs.Add(new Job { what = what, p = p, mph = 0f, hold = 0.25f, hands = hands }); return p;
            }
            var arms = new[] { "OLD", "NEW" };
            foreach (float mph in new[] { 45f, 90f })
                yield return Arms(arms, 3f, () =>
                {
                    foreach (float dx in new[] { 0f, 0.5f, 0.8f, 0.95f })
                    {
                        float X = laneX; laneX += 70f; Floor(X);
                        // (the W-beam is 5.5 cm thick: Prism has no end caps, as the game's has none)
                        Prism("Guardrail", WBeam, new Vector3(X, 0f, 40f), Vector3.right, Vector3.forward, 30f, 9, wallPhys);
                        for (int k = 0; k < 8; k++) Put($"rail end, {dx * 100f:0} cm beside the nose's middle, {mph:0} mph", X, mph, 0f, dx, k);
                    }
                    foreach (float dx in new[] { 0f, 0.4f, 0.8f })
                    {
                        float X = laneX; laneX += 70f; Floor(X); Block("Post", new Vector3(X, 1.5f, 10f), new Vector3(0.2f, 3f, 0.2f), 0f);
                        for (int k = 0; k < 8; k++) Put($"post, {dx * 100f:0} cm beside the nose's middle, {mph:0} mph", X, mph, 0f, dx, k);
                    }
                    {
                        float X = laneX; laneX += 70f; Floor(X); Block("Wall", new Vector3(X + 8f, 1.5f, 10f), new Vector3(1f, 3f, 60f), 0f); Block("Wall", new Vector3(X, 1.5f, 25f), new Vector3(40f, 3f, 1f), 0f);
                        for (int k = 0; k < 8; k++) Put($"into an inner corner at 20 deg, {mph:0} mph", X, mph, 20f, -2f, k);
                    }
                    {
                        float X = laneX; laneX += 70f; Floor(X); Block("Wall", new Vector3(X + 1.6f, 1.5f, 60f), new Vector3(1f, 3f, 120f), 0f); Block("Wall", new Vector3(X - 1.6f, 1.5f, 60f), new Vector3(1f, 3f, 120f), 0f);
                        for (int k = 0; k < 8; k++) Put($"an alley 2.2 m wide, 2 deg off, {mph:0} mph", X, mph, 2f, -0.4f, k);
                    }
                    {
                        // a rail around a bend of 90 m, straight panels of 4 m
                        float X = laneX; laneX += 140f; Sheet("Roads", new[] { X - 60f, X - 20f, X, X + 20f, X + 70f }, -80f, 320f, 4f, (x, z) => 0f, 8, slide);
                        const float R = 90f; for (int i = -5; i < 25; i++) { float a = i * 4f / R; var mid = new Vector3(X - R + (R + 1.3f) * Mathf.Cos(a), 0f, (R + 1.3f) * Mathf.Sin(a)); Block("Guardrail", mid + Vector3.up * 0.635f, new Vector3(0.055f, 0.31f, 4.06f), -a * Mathf.Rad2Deg); }
                        for (int k = 0; k < 8; k++) Put($"a rail around a bend of 90 m, {mph:0} mph, no steering", X, mph, 0f, 0f, k, null, 2f);
                    }
                    {
                        // panels 6 cm out of line, a gap of 10 cm between them
                        float X = laneX; laneX += 70f; Floor(X); for (int i = 0; i < 50; i++) Block("Wall", new Vector3(X + 1.5f + (i % 2) * 0.06f, 0.6f, i * 4f), new Vector3(0.2f, 1.2f, 3.9f), 0f);
                        for (int k = 0; k < 8; k++) Put($"along panels 6 cm out of line, 4 deg, {mph:0} mph", X, mph, 4f, 0f, k);
                    }
                    {
                        // a thin wall with the whole car on the wrong half: 10 cm in from the side, square
                        float X = laneX; laneX += 70f; Floor(X); Block("Wall", new Vector3(X, 0.5f, 10f), new Vector3(30f, 1f, 0.15f), 0f);
                        for (int k = 0; k < 8; k++) Put($"backwards into a wall, {mph:0} mph", X, -mph, 180f, 0f, k);
                    }
                });
            yield return Arms(arms, 5f, () =>
            {
                {
                    float X = laneX; laneX += 70f; Floor(X); Block("Wall", new Vector3(X + 1.38f, 1.5f, 60f), new Vector3(1f, 3f, 240f), 0f);
                    for (int k = 0; k < 8; k++) Put("from a stand along a wall 2 cm away, steering into it", X, 0f, 0f, 0f, k, (c, t) => { c.throttleInput = 1f; c.steerInput = 0.4f; });
                }
                {
                    float X = laneX; laneX += 70f; Floor(X); Block("Wall", new Vector3(X, 1.5f, -14f), new Vector3(30f, 3f, 1f), 0f);
                    for (int k = 0; k < 8; k++) Put("backing off a wall it stands against", X, 0f, 0f, 0f, k, (c, t) => { c.throttleInput = 0f; c.brakeInput = 1f; }, 17f);
                }
                foreach (float up in new[] { 1.2f, 3f })
                {
                    float X = laneX; laneX += 70f; Floor(X); Prism("WallColl", Jersey, new Vector3(X, 0f, 40f), Vector3.right, Vector3.forward, 100f, 9, wallPhys);
                    for (int k = 0; k < 8; k++) { var p = Put($"comes down on a Jersey barrier from {up:0.0} m, 60 mph", X, 60f, 0f, (k - 3.5f) * 0.15f, k); p.transform.position = p.rb.position = p.transform.position + Vector3.up * up; }
                }
                {
                    float X = laneX; laneX += 70f; Floor(X); Block("Roof", new Vector3(X, 1.5f, 40f), new Vector3(20f, 3f, 200f), 0f);
                    for (int k = 0; k < 8; k++) { var p = Put("comes down on a flat roof from 2 m, 60 mph", X, 60f, 0f, 0f, k); p.transform.position = p.rb.position = p.transform.position + Vector3.up * 5f; p.groundY = q => 3f; }
                }
            });
            Physics.IgnoreLayerCollision(2, 2, false);
        }
    }
}
