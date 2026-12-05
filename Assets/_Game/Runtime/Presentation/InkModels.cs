using UnityEngine;

namespace DiceMania.Presentation
{
    /// <summary>
    /// The hand-drawn cast, built from simple parts (original designs). Every model fits a unit box centred on the origin
    /// (feet at y = -0.5) and faces +x, like the shapes it replaces, so sizes and facing in the game stay the same.
    /// Vertex alpha 1 = takes the entity's colour (body), alpha 0 = fixed paint (eyes, skin, hair).
    /// Written to prefabs by Dice Mania > Setup > Apply Hand-Drawn Models.
    /// </summary>
    public static partial class InkModels
    {
        static readonly Color Tint = new Color(1, 1, 1, 1);
        static Color TintDark(float k) => new Color(0, 0, 0, k);      // the entity colour, darkened
        static Color TintLight(float k) => new Color(1, 1, 1, k);     // the entity colour, lightened
        static Color Paint(float r, float g, float b) => new Color(r, g, b, 0);
        static readonly Color White = Paint(0.97f, 0.96f, 0.92f);
        static readonly Color Ink = Paint(0.15f, 0.12f, 0.11f);
        static readonly Color Skin = Paint(0.93f, 0.76f, 0.6f);
        static readonly Color SkinDark = Paint(0.72f, 0.52f, 0.38f);
        static readonly Color Hair = Paint(0.18f, 0.13f, 0.11f);
        static readonly Color Gold = Paint(0.98f, 0.8f, 0.3f);
        static readonly Color Red = Paint(0.85f, 0.2f, 0.18f);

        static Quaternion Rot(float x, float y, float z) => Quaternion.Euler(x, y, z);

        /// <summary>Two cartoon eyes looking forward (+x) at height <paramref name="y"/>, <paramref name="gap"/> apart.</summary>
        static void Eyes(InkMesh m, float x, float y, float gap, float r, bool angry = false, float pupil = 0.5f)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ellipsoid(new Vector3(x, y, s * gap * 0.5f), new Vector3(r * 0.6f, r, r * 0.85f), White, 1);
                m.Ellipsoid(new Vector3(x + r * 0.45f, y - r * 0.1f, s * gap * 0.5f), new Vector3(r * 0.25f, r * pupil, r * pupil * 0.8f), Ink, 1);
                if (angry)
                    m.Box(new Vector3(x + r * 0.2f, y + r * 1.05f, s * gap * 0.5f), new Vector3(r * 0.35f, r * 0.28f, r * 1.5f), Ink, Rot(s * 22f, 0, 0));
            }
        }

        /// <summary>Two shoes. They swing with the walk cycle from the hip (the legs' top, or just under the body).</summary>
        static void Feet(InkMesh m, float x, float gap, float r, Color c)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                m.SetLimb(s < 0 ? InkMesh.LegL : InkMesh.LegR, hipY);
                m.Ellipsoid(new Vector3(x, -0.5f + r * 0.6f, s * gap * 0.5f), new Vector3(r * 1.3f, r * 0.6f, r), c, 1);
            }
            m.Body();
            hipY = -0.2f;
        }

        // ------------------------------------------------------------------ the hero

        /// <summary>A student with a backpack. Body takes the hero colour.</summary>
        public static Mesh Student()
        {
            var m = new InkMesh();
            Feet(m, 0.04f, 0.26f, 0.1f, Paint(0.25f, 0.2f, 0.18f));
            m.Ellipsoid(new Vector3(0f, -0.14f, 0f), new Vector3(0.27f, 0.3f, 0.27f), Tint);                 // kurta / shirt
            m.Box(new Vector3(0.2f, -0.02f, 0f), new Vector3(0.1f, 0.22f, 0.06f), TintLight(0.55f), Rot(0, 0, -18)); // collar placket
            for (int s = -1; s <= 1; s += 2)
            {
                m.SetLimb(s < 0 ? InkMesh.ArmL : InkMesh.ArmR, 0.02f);
                m.Ellipsoid(new Vector3(0.02f, -0.14f, s * 0.29f), new Vector3(0.09f, 0.18f, 0.08f), TintDark(0.85f), 1, Rot(s * 12f, 0, 0)); // arm
                m.Sphere(new Vector3(0.05f, -0.31f, s * 0.31f), 0.06f, Skin, 1);                             // hand
                m.Body();
            }
            m.Box(new Vector3(-0.26f, -0.1f, 0f), new Vector3(0.16f, 0.34f, 0.34f), Paint(0.42f, 0.36f, 0.24f));  // backpack
            m.Box(new Vector3(-0.17f, -0.04f, 0f), new Vector3(0.03f, 0.3f, 0.36f), Paint(0.3f, 0.25f, 0.17f));   // straps
            m.Sphere(new Vector3(0.02f, 0.25f, 0f), 0.23f, Skin);                                              // head
            m.Ellipsoid(new Vector3(-0.03f, 0.33f, 0f), new Vector3(0.24f, 0.17f, 0.245f), Hair);              // hair
            m.Ellipsoid(new Vector3(0.15f, 0.4f, 0.04f), new Vector3(0.09f, 0.06f, 0.15f), Hair, 1, Rot(0, 0, -20)); // fringe
            for (int s = -1; s <= 1; s += 2)
                m.Ellipsoid(new Vector3(0.22f, 0.26f, s * 0.085f), new Vector3(0.02f, 0.045f, 0.03f), Ink, 1);  // eyes
            m.Ellipsoid(new Vector3(0.2f, 0.15f, 0f), new Vector3(0.02f, 0.015f, 0.05f), SkinDark, 1);          // smile
            return m.ToMesh("Ink_Student");
        }

        // ------------------------------------------------------------------ regular enemies (by shape)

        /// <summary>A round blob critter with big eyes and stubby feet (Sphere enemies).</summary>
        public static Mesh Blob()
        {
            var m = new InkMesh();
            Feet(m, 0.05f, 0.42f, 0.12f, TintDark(0.6f));
            m.Ellipsoid(new Vector3(0f, -0.04f, 0f), new Vector3(0.47f, 0.42f, 0.45f), Tint, 2, null, 0.03f, 3);
            m.Ellipsoid(new Vector3(0.12f, -0.22f, 0f), new Vector3(0.3f, 0.16f, 0.3f), TintLight(0.6f), 1);  // belly
            for (int s = -1; s <= 1; s += 2)
                m.Cylinder(new Vector3(-0.02f, 0.3f, s * 0.2f), new Vector3(-0.08f, 0.52f, s * 0.3f), 0.07f, 0f, TintDark(0.7f), 6); // horns
            Eyes(m, 0.34f, 0.1f, 0.32f, 0.12f, true);
            m.Box(new Vector3(0.43f, -0.1f, 0f), new Vector3(0.04f, 0.04f, 0.16f), Ink);                      // frown
            return m.ToMesh("Ink_Blob");
        }

        /// <summary>A boxy little golem (Cube enemies).</summary>
        public static Mesh Golem()
        {
            var m = new InkMesh();
            for (int s = -1; s <= 1; s += 2)
                m.Box(new Vector3(0f, -0.4f, s * 0.2f), new Vector3(0.28f, 0.2f, 0.2f), TintDark(0.55f));      // legs
            m.Box(new Vector3(0f, 0.0f, 0f), new Vector3(0.72f, 0.62f, 0.78f), Tint);                          // body
            m.Box(new Vector3(0f, 0.34f, 0f), new Vector3(0.6f, 0.1f, 0.66f), TintDark(0.75f));                // brow ledge
            for (int s = -1; s <= 1; s += 2)
                m.Box(new Vector3(0.05f, -0.05f, s * 0.47f), new Vector3(0.22f, 0.42f, 0.16f), TintDark(0.8f), Rot(s * -8f, 0, 0)); // fists
            Eyes(m, 0.37f, 0.12f, 0.36f, 0.1f, true, 0.45f);
            m.Box(new Vector3(0.37f, -0.13f, 0f), new Vector3(0.03f, 0.07f, 0.3f), Ink);                       // mouth
            for (int k = -1; k <= 1; k++)
                m.Box(new Vector3(0.38f, -0.1f, k * 0.09f), new Vector3(0.03f, 0.05f, 0.04f), White);          // teeth
            return m.ToMesh("Ink_Golem");
        }

        /// <summary>A crystal imp with one big eye and little wings (Diamond enemies).</summary>
        public static Mesh Imp()
        {
            var m = new InkMesh();
            m.BeginPart();
            // Faceted crystal body (octahedron, stretched).
            Vector3 top = new Vector3(0, 0.5f, 0), bot = new Vector3(0, -0.5f, 0);
            Vector3[] ring = { new(0.34f, 0.02f, 0), new(0, 0.02f, 0.34f), new(-0.34f, 0.02f, 0), new(0, 0.02f, -0.34f) };
            for (int i = 0; i < 4; i++)
            {
                var a = ring[i]; var b = ring[(i + 1) % 4];
                foreach (var apex in new[] { top, bot })
                {
                    var n = Vector3.Cross(b - a, apex - a).normalized;
                    if (Vector3.Dot(n, (a + b + apex)) < 0) n = -n;
                    int i0 = m.Add(a, n, i % 2 == 0 ? Tint : TintDark(0.82f)), i1 = m.Add(b, n, i % 2 == 0 ? Tint : TintDark(0.82f)),
                        i2 = m.Add(apex, n, i % 2 == 0 ? Tint : TintDark(0.82f));
                    m.Tri(i0, i1, i2, n);
                }
            }
            m.EndPart();
            for (int s = -1; s <= 1; s += 2)
                m.Box(new Vector3(-0.1f, 0.12f, s * 0.4f), new Vector3(0.32f, 0.03f, 0.3f), TintLight(0.6f), Rot(s * 25f, 20f * s, 0)); // wings
            m.Ellipsoid(new Vector3(0.22f, 0.08f, 0f), new Vector3(0.1f, 0.15f, 0.15f), White, 1);
            m.Ellipsoid(new Vector3(0.3f, 0.06f, 0f), new Vector3(0.04f, 0.08f, 0.07f), Ink, 1);
            m.Box(new Vector3(0.25f, 0.27f, 0f), new Vector3(0.05f, 0.05f, 0.26f), Ink, Rot(0, 0, -10));
            return m.ToMesh("Ink_Imp");
        }

        /// <summary>A sheet ghost with a little scythe (the Reaper).</summary>
        public static Mesh Ghost()
        {
            var m = new InkMesh();
            m.Ellipsoid(new Vector3(0, 0.08f, 0), new Vector3(0.36f, 0.38f, 0.36f), Tint);
            m.Cylinder(new Vector3(0, -0.45f, 0), new Vector3(0, 0.06f, 0), 0.4f, 0.36f, Tint, 12);
            for (int k = 0; k < 6; k++)
            {
                float a = k * Mathf.PI / 3f;
                m.Sphere(new Vector3(Mathf.Cos(a) * 0.33f, -0.44f, Mathf.Sin(a) * 0.33f), 0.09f, Tint, 1);   // hem
            }
            m.Ellipsoid(new Vector3(0.3f, 0.14f, -0.1f), new Vector3(0.03f, 0.08f, 0.05f), Ink, 1);
            m.Ellipsoid(new Vector3(0.3f, 0.14f, 0.1f), new Vector3(0.03f, 0.08f, 0.05f), Ink, 1);
            m.Ellipsoid(new Vector3(0.32f, -0.02f, 0f), new Vector3(0.03f, 0.05f, 0.06f), Ink, 1);
            m.Cylinder(new Vector3(0.1f, -0.45f, 0.42f), new Vector3(0.05f, 0.5f, 0.42f), 0.025f, 0.025f, Paint(0.45f, 0.3f, 0.2f), 6);
            m.Box(new Vector3(0.18f, 0.46f, 0.42f), new Vector3(0.32f, 0.07f, 0.03f), Paint(0.75f, 0.78f, 0.82f), Rot(0, 0, -20));
            return m.ToMesh("Ink_Ghost");
        }

        /// <summary>A little turret on legs (the Spinner).</summary>
        public static Mesh Turret()
        {
            var m = new InkMesh();
            for (int k = 0; k < 3; k++)
            {
                float a = k * Mathf.PI * 2f / 3f;
                m.Cylinder(new Vector3(0, -0.2f, 0), new Vector3(Mathf.Cos(a) * 0.4f, -0.5f, Mathf.Sin(a) * 0.4f), 0.05f, 0.04f, TintDark(0.5f), 6);
            }
            m.Cylinder(new Vector3(0, -0.28f, 0), new Vector3(0, 0.05f, 0), 0.36f, 0.3f, Tint, 14);
            m.Ellipsoid(new Vector3(0, 0.1f, 0), new Vector3(0.3f, 0.24f, 0.3f), TintLight(0.75f));
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI / 2f;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                m.Cylinder(d * 0.2f + Vector3.up * 0.08f, d * 0.5f + Vector3.up * 0.08f, 0.06f, 0.06f, Paint(0.3f, 0.28f, 0.3f), 8);
            }
            Eyes(m, 0.26f, 0.2f, 0.2f, 0.07f, true);
            return m.ToMesh("Ink_Turret");
        }

        // ------------------------------------------------------------------ bosses

        /// <summary>The Croupier: a dealer in a waistcoat and visor with a fan of cards.</summary>
        public static Mesh Croupier()
        {
            var m = new InkMesh();
            for (int s = -1; s <= 1; s += 2)
                m.Cylinder(new Vector3(0, -0.5f, s * 0.1f), new Vector3(0, -0.2f, s * 0.1f), 0.07f, 0.08f, Paint(0.15f, 0.14f, 0.18f), 8);
            m.Ellipsoid(new Vector3(0, -0.05f, 0), new Vector3(0.22f, 0.24f, 0.25f), Tint);                   // waistcoat
            m.Box(new Vector3(0.17f, -0.03f, 0f), new Vector3(0.08f, 0.32f, 0.12f), White);                   // shirt front
            m.Box(new Vector3(0.22f, 0.13f, 0f), new Vector3(0.05f, 0.06f, 0.16f), Ink);                      // bow tie
            for (int s = -1; s <= 1; s += 2)
                m.Ellipsoid(new Vector3(0.06f, -0.04f, s * 0.26f), new Vector3(0.07f, 0.17f, 0.07f), White, 1, Rot(s * 30f, 0, -25f));
            m.Sphere(new Vector3(0.02f, 0.29f, 0f), 0.16f, Skin);
            m.Ellipsoid(new Vector3(-0.03f, 0.35f, 0f), new Vector3(0.16f, 0.1f, 0.165f), Hair);
            m.Box(new Vector3(0.1f, 0.4f, 0f), new Vector3(0.22f, 0.02f, 0.3f), Paint(0.2f, 0.65f, 0.4f), Rot(0, 0, -12)); // green visor
            m.Ellipsoid(new Vector3(0.15f, 0.27f, 0f), new Vector3(0.02f, 0.03f, 0.1f), Ink, 1);              // eyes band
            m.Box(new Vector3(0.14f, 0.2f, 0f), new Vector3(0.03f, 0.015f, 0.09f), Hair);                     // moustache
            for (int k = 0; k < 4; k++)                                                                      // fan of cards
                m.Box(new Vector3(0.22f, 0.02f + k * 0.01f, 0.32f), new Vector3(0.015f, 0.18f, 0.12f), k % 2 == 0 ? White : Red,
                      Rot((k - 1.5f) * 18f, 0, -10f));
            return m.ToMesh("Ink_Croupier");
        }

        /// <summary>Snake Eyes: a coiled snake whose eyes are two dice showing one pip.</summary>
        public static Mesh SnakeEyes()
        {
            var m = new InkMesh();
            for (int k = 0; k < 9; k++)                                                                      // coils
            {
                float a = k * 0.9f;
                float r = 0.36f - k * 0.025f;
                m.Sphere(new Vector3(Mathf.Cos(a) * r, -0.4f + k * 0.035f, Mathf.Sin(a) * r), 0.13f, k % 2 == 0 ? Tint : TintDark(0.8f), 1);
            }
            m.Cylinder(new Vector3(-0.05f, -0.2f, 0), new Vector3(0.05f, 0.12f, 0), 0.15f, 0.13f, Tint, 10);    // neck
            m.Ellipsoid(new Vector3(0.12f, 0.2f, 0), new Vector3(0.24f, 0.15f, 0.2f), Tint);                     // head
            for (int s = -1; s <= 1; s += 2)
            {
                m.Box(new Vector3(0.14f, 0.38f, s * 0.12f), new Vector3(0.16f, 0.16f, 0.16f), White, Rot(0, s * 12f, 0)); // dice eyes
                m.Ellipsoid(new Vector3(0.23f, 0.38f, s * 0.12f), new Vector3(0.012f, 0.035f, 0.035f), Red, 1);
            }
            m.Box(new Vector3(0.4f, 0.17f, 0), new Vector3(0.14f, 0.012f, 0.025f), Red);                          // tongue
            for (int s = -1; s <= 1; s += 2)
                m.Box(new Vector3(0.48f, 0.17f, s * 0.025f), new Vector3(0.05f, 0.012f, 0.02f), Red, Rot(0, s * 35f, 0));
            return m.ToMesh("Ink_SnakeEyes");
        }

        /// <summary>The House: a little casino house with window eyes and a door mouth.</summary>
        public static Mesh House()
        {
            var m = new InkMesh();
            m.Box(new Vector3(0, -0.15f, 0), new Vector3(0.66f, 0.7f, 0.76f), Tint);                          // walls
            m.BeginPart();                                                                                    // roof prism
            Color roof = Paint(0.62f, 0.2f, 0.18f);
            Vector3 a0 = new(-0.42f, 0.2f, -0.46f), a1 = new(0.42f, 0.2f, -0.46f), b0 = new(-0.42f, 0.2f, 0.46f), b1 = new(0.42f, 0.2f, 0.46f);
            Vector3 r0 = new(0f, 0.5f, -0.46f), r1 = new(0f, 0.5f, 0.46f);
            m.Quad(a0, r0, r1, b0, roof); m.Quad(a1, b1, r1, r0, roof);
            int t0 = m.Add(a0, Vector3.back, roof), t1 = m.Add(a1, Vector3.back, roof), t2 = m.Add(r0, Vector3.back, roof);
            m.Tri(t0, t1, t2, Vector3.back);
            int u0 = m.Add(b0, Vector3.forward, roof), u1 = m.Add(b1, Vector3.forward, roof), u2 = m.Add(r1, Vector3.forward, roof);
            m.Tri(u0, u1, u2, Vector3.forward);
            m.Quad(a0, b0, b1, a1, roof);
            m.EndPart();
            m.Box(new Vector3(0.1f, 0.42f, 0.25f), new Vector3(0.1f, 0.2f, 0.1f), Paint(0.45f, 0.4f, 0.38f)); // chimney
            for (int s = -1; s <= 1; s += 2)
            {
                m.Box(new Vector3(0.335f, 0.02f, s * 0.2f), new Vector3(0.02f, 0.17f, 0.17f), Paint(1f, 0.9f, 0.4f)); // glowing windows
                m.Box(new Vector3(0.345f, 0.03f, s * 0.2f), new Vector3(0.02f, 0.08f, 0.06f), Ink);                 // pupils
                m.Box(new Vector3(0.345f, 0.13f, s * 0.2f), new Vector3(0.02f, 0.035f, 0.22f), Ink, Rot(s * 18f, 0, 0)); // brows
            }
            m.Box(new Vector3(0.335f, -0.33f, 0f), new Vector3(0.02f, 0.3f, 0.2f), Paint(0.3f, 0.12f, 0.1f));  // door / mouth
            m.Box(new Vector3(0.35f, -0.22f, 0f), new Vector3(0.02f, 0.04f, 0.2f), White);                      // teeth
            m.Box(new Vector3(0.34f, 0.23f, 0f), new Vector3(0.02f, 0.06f, 0.4f), Gold);                        // sign
            return m.ToMesh("Ink_House");
        }

        /// <summary>The Sandal Mom: in a sari, hair in a bun, one sandal raised.</summary>
        public static Mesh Mom()
        {
            var m = new InkMesh();
            m.Cylinder(new Vector3(0, -0.5f, 0), new Vector3(0, 0.02f, 0), 0.34f, 0.2f, Tint, 16);             // sari skirt
            m.Ellipsoid(new Vector3(0, 0.06f, 0), new Vector3(0.18f, 0.16f, 0.2f), TintDark(0.8f));             // blouse
            m.Box(new Vector3(0.05f, -0.1f, 0.0f), new Vector3(0.05f, 0.62f, 0.12f), Gold, Rot(28f, 0, 0));     // border of the drape
            m.Cylinder(new Vector3(0, -0.47f, 0), new Vector3(0, -0.43f, 0), 0.345f, 0.335f, Gold, 16);         // hem border
            m.Ellipsoid(new Vector3(0.0f, -0.0f, -0.2f), new Vector3(0.06f, 0.15f, 0.06f), Skin, 1, Rot(-20, 0, 0));   // lower arm (hip)
            m.Cylinder(new Vector3(0.0f, 0.12f, 0.19f), new Vector3(0.05f, 0.42f, 0.24f), 0.05f, 0.045f, Skin, 8);    // raised arm
            m.Box(new Vector3(0.07f, 0.49f, 0.25f), new Vector3(0.1f, 0.03f, 0.22f), Paint(0.48f, 0.3f, 0.17f), Rot(70f, 0, 10f)); // sandal
            m.Sphere(new Vector3(0.02f, 0.29f, 0f), 0.15f, Skin);
            m.Ellipsoid(new Vector3(-0.03f, 0.34f, 0f), new Vector3(0.155f, 0.11f, 0.16f), Hair);
            m.Sphere(new Vector3(-0.15f, 0.36f, 0f), 0.08f, Hair, 1);                                            // bun
            m.Ellipsoid(new Vector3(0.165f, 0.33f, 0f), new Vector3(0.008f, 0.014f, 0.014f), Red, 1);            // bindi
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ellipsoid(new Vector3(0.15f, 0.29f, s * 0.055f), new Vector3(0.015f, 0.025f, 0.02f), Ink, 1);
                m.Box(new Vector3(0.155f, 0.32f, s * 0.055f), new Vector3(0.01f, 0.012f, 0.05f), Ink, Rot(s * 25f, 0, 0)); // cross brows
            }
            m.Box(new Vector3(0.16f, 0.22f, 0f), new Vector3(0.01f, 0.015f, 0.06f), Paint(0.6f, 0.2f, 0.2f));    // stern mouth
            return m.ToMesh("Ink_Mom");
        }

        // ------------------------------------------------------------------ props

        /// <summary>A rubber sandal (the Sandal Mom's projectile).</summary>
        public static Mesh Sandal()
        {
            var m = new InkMesh();
            m.Ellipsoid(new Vector3(0, -0.35f, 0), new Vector3(0.5f, 0.08f, 0.22f), Paint(0.5f, 0.32f, 0.18f), 2);
            m.Ellipsoid(new Vector3(0.08f, -0.25f, 0), new Vector3(0.18f, 0.06f, 0.2f), Paint(0.15f, 0.45f, 0.75f), 1);   // strap
            m.Cylinder(new Vector3(0.24f, -0.3f, 0), new Vector3(0.12f, -0.2f, 0), 0.025f, 0.02f, Paint(0.15f, 0.45f, 0.75f), 6);
            return m.ToMesh("Ink_Sandal");
        }

        /// <summary>A gold coin standing on its edge.</summary>
        public static Mesh Coin()
        {
            var m = new InkMesh();
            m.Cylinder(new Vector3(0, 0, -0.1f), new Vector3(0, 0, 0.1f), 0.45f, 0.45f, Tint, 18);
            m.Cylinder(new Vector3(0, 0, -0.12f), new Vector3(0, 0, 0.12f), 0.22f, 0.22f, TintDark(0.8f), 12);
            return m.ToMesh("Ink_Coin");
        }

        /// <summary>A treasure chest with iron bands.</summary>
        public static Mesh Chest()
        {
            var m = new InkMesh();
            m.Box(new Vector3(0, -0.2f, 0), new Vector3(0.9f, 0.55f, 0.62f), Tint);
            m.Cylinder(new Vector3(-0.45f, 0.08f, 0), new Vector3(0.45f, 0.08f, 0), 0.31f, 0.31f, TintDark(0.85f), 12);
            foreach (float x in new[] { -0.3f, 0.3f })
                m.Box(new Vector3(x, -0.05f, 0), new Vector3(0.08f, 0.85f, 0.66f), Paint(0.32f, 0.3f, 0.3f));
            m.Box(new Vector3(0, 0.0f, 0.33f), new Vector3(0.14f, 0.18f, 0.04f), Gold);
            return m.ToMesh("Ink_Chest");
        }

        /// <summary>A small heart (heal pickup).</summary>
        public static Mesh Heart()
        {
            var m = new InkMesh();
            m.Sphere(new Vector3(0, 0.1f, -0.17f), 0.25f, Tint);
            m.Sphere(new Vector3(0, 0.1f, 0.17f), 0.25f, Tint);
            m.Cylinder(new Vector3(0, 0.05f, 0), new Vector3(0, -0.45f, 0), 0.34f, 0.0f, Tint, 12);
            return m.ToMesh("Ink_Heart");
        }
    }
}
