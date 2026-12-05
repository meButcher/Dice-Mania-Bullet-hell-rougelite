using UnityEngine;

namespace DiceMania.Presentation
{
    /// <summary>
    /// The playable heroes, each its own figure (original designs): the Roller (student with headphones and a die charm),
    /// the Gambler (lanky card sharp in a fedora), the Bulwark (stocky cricket keeper with a helmet, shield and bat) and the
    /// Mimic (hoodie with cat ears, a split mask and a shape-shifting goo arm). Same rules as <see cref="InkModels"/>:
    /// unit box, feet at y = -0.5, facing +x; vertex alpha 1 = the hero's colour. Legs and arms are tagged for the walk cycle.
    /// </summary>
    public static partial class InkModels
    {
        /// <summary>Model per hero id (Characters sheet); null = the plain student.</summary>
        public static Mesh Hero(string id)
        {
            switch (id)
            {
                case "roller": return Roller();
                case "gambler": return Gambler();
                case "bulwark": return Bulwark();
                case "mimic": return Mimic();
                default: return null;
            }
        }

        static void PipDie(InkMesh m, Vector3 c, float size, Quaternion rot)
        {
            m.Box(c, new Vector3(size, size, size), White, rot);
            float o = size * 0.52f, p = size * 0.11f;
            m.Sphere(c + rot * new Vector3(o, 0f, 0f), p, Ink, 1);                     // 1 on the front
            m.Sphere(c + rot * new Vector3(0f, o, size * 0.22f), p, Red, 1);           // 2 on top
            m.Sphere(c + rot * new Vector3(0f, o, -size * 0.22f), p, Red, 1);
        }

        // ------------------------------------------------------------------ the Roller

        /// <summary>The student with a backpack, plus headphones round the neck and a big die charm on the bag.</summary>
        public static Mesh Roller()
        {
            var m = new InkMesh();
            Feet(m, 0.04f, 0.26f, 0.1f, Paint(0.92f, 0.92f, 0.9f));                                            // sneakers
            m.Ellipsoid(new Vector3(0f, -0.14f, 0f), new Vector3(0.27f, 0.3f, 0.27f), Tint);                   // hoodie
            m.Box(new Vector3(0.24f, -0.2f, 0f), new Vector3(0.04f, 0.12f, 0.22f), TintDark(0.75f));            // front pocket
            for (int s = -1; s <= 1; s += 2)
            {
                m.SetLimb(s < 0 ? InkMesh.ArmL : InkMesh.ArmR, 0.02f);
                m.Ellipsoid(new Vector3(0.02f, -0.14f, s * 0.29f), new Vector3(0.09f, 0.18f, 0.08f), TintDark(0.85f), 1, Rot(s * 12f, 0, 0));
                m.Sphere(new Vector3(0.05f, -0.31f, s * 0.31f), 0.06f, Skin, 1);
                m.Body();
            }
            m.Box(new Vector3(-0.26f, -0.1f, 0f), new Vector3(0.16f, 0.34f, 0.34f), Paint(0.42f, 0.36f, 0.24f)); // backpack
            m.Box(new Vector3(-0.17f, -0.04f, 0f), new Vector3(0.03f, 0.3f, 0.36f), Paint(0.3f, 0.25f, 0.17f));  // straps
            m.Cylinder(new Vector3(-0.34f, 0.0f, 0.12f), new Vector3(-0.36f, -0.12f, 0.12f), 0.008f, 0.008f, Ink, 4); // charm string
            PipDie(m, new Vector3(-0.37f, -0.17f, 0.12f), 0.1f, Rot(20, 30, 10));                             // die charm
            m.Sphere(new Vector3(0.02f, 0.25f, 0f), 0.23f, Skin);                                              // head
            m.Ellipsoid(new Vector3(-0.03f, 0.33f, 0f), new Vector3(0.24f, 0.17f, 0.245f), Hair);              // hair
            m.Ellipsoid(new Vector3(0.15f, 0.4f, 0.04f), new Vector3(0.09f, 0.06f, 0.15f), Hair, 1, Rot(0, 0, -20));
            // Headphones round the neck.
            m.Cylinder(new Vector3(0.0f, 0.06f, -0.2f), new Vector3(0.0f, 0.06f, 0.2f), 0.025f, 0.025f, Ink, 6);
            for (int s = -1; s <= 1; s += 2)
                m.Cylinder(new Vector3(0.02f, 0.06f, s * 0.2f), new Vector3(0.02f, 0.06f, s * 0.26f), 0.07f, 0.07f, TintDark(0.55f), 12);
            for (int s = -1; s <= 1; s += 2)
                m.Ellipsoid(new Vector3(0.22f, 0.26f, s * 0.085f), new Vector3(0.02f, 0.045f, 0.03f), Ink, 1);   // eyes
            m.Ellipsoid(new Vector3(0.2f, 0.15f, 0f), new Vector3(0.02f, 0.015f, 0.05f), SkinDark, 1);          // smile
            return m.ToMesh("Ink_HeroRoller");
        }

        // ------------------------------------------------------------------ the Gambler

        /// <summary>A lanky card sharp: fedora, waistcoat in the hero colour, bow tie, a fan of cards and a die flicked up.</summary>
        public static Mesh Gambler()
        {
            var m = new InkMesh();
            Legs(m, -0.1f, 0.16f, 0.05f, Paint(0.16f, 0.16f, 0.2f));                                           // long thin trousers
            Feet(m, 0.05f, 0.16f, 0.07f, Paint(0.12f, 0.1f, 0.1f));                                            // pointy shoes
            m.Ellipsoid(new Vector3(0f, 0.04f, 0f), new Vector3(0.15f, 0.2f, 0.17f), White);                  // shirt
            m.Ellipsoid(new Vector3(0f, 0.02f, 0f), new Vector3(0.155f, 0.19f, 0.175f), Tint, 2);             // waistcoat
            m.Box(new Vector3(0.14f, 0.06f, 0f), new Vector3(0.03f, 0.22f, 0.07f), White);                      // shirt front
            for (int k = 0; k < 3; k++) m.Sphere(new Vector3(0.155f, 0.0f + k * 0.05f, 0.05f), 0.012f, Gold, 1);
            m.Box(new Vector3(0.16f, 0.17f, 0f), new Vector3(0.03f, 0.04f, 0.1f), Red);                         // bow tie
            m.Sphere(new Vector3(0.17f, 0.17f, 0f), 0.022f, Red, 1);
            // Left hand: a fan of cards held low. Right hand: flicking a die up.
            Arm(m, new Vector3(0.0f, 0.15f, -0.17f), new Vector3(0.18f, -0.04f, -0.22f), 0.04f, TintDark(0.8f), Skin);
            m.SetLimb(InkMesh.ArmL, 0.15f);
            for (int k = -1; k <= 1; k++)
            {
                var q = Rot(k * 22f, 0, -10);
                m.Box(new Vector3(0.24f, 0.02f, -0.22f + k * 0.03f), new Vector3(0.01f, 0.13f, 0.09f), White, q);
                m.Sphere(new Vector3(0.247f, 0.03f, -0.22f + k * 0.03f), 0.018f, k == 0 ? Red : Ink, 1);
            }
            m.Body();
            Arm(m, new Vector3(0.0f, 0.15f, 0.17f), new Vector3(0.14f, 0.3f, 0.2f), 0.04f, TintDark(0.8f), Skin);
            PipDie(m, new Vector3(0.18f, 0.42f, 0.2f), 0.07f, Rot(30, 20, 40));
            // Head, fedora, sly look.
            m.Sphere(new Vector3(0.03f, 0.32f, 0f), 0.13f, Skin);
            m.Ellipsoid(new Vector3(0.02f, 0.27f, 0f), new Vector3(0.12f, 0.06f, 0.13f), Paint(0.3f, 0.2f, 0.14f), 1); // stubble line
            m.Cylinder(new Vector3(0.0f, 0.39f, 0f), new Vector3(0.0f, 0.405f, 0f), 0.24f, 0.24f, Paint(0.18f, 0.17f, 0.2f), 16); // brim
            m.Cylinder(new Vector3(0.0f, 0.4f, 0f), new Vector3(0.0f, 0.52f, 0f), 0.14f, 0.12f, Paint(0.2f, 0.19f, 0.23f), 14);   // crown
            m.Cylinder(new Vector3(0.0f, 0.41f, 0f), new Vector3(0.0f, 0.44f, 0f), 0.142f, 0.138f, TintDark(0.7f), 14);           // band
            m.Box(new Vector3(0.0f, 0.525f, 0f), new Vector3(0.18f, 0.02f, 0.03f), Paint(0.16f, 0.15f, 0.18f));                   // crease
            m.Ellipsoid(new Vector3(0.155f, 0.33f, -0.045f), new Vector3(0.012f, 0.025f, 0.02f), Ink, 1);       // open eye
            m.Box(new Vector3(0.157f, 0.33f, 0.045f), new Vector3(0.01f, 0.01f, 0.04f), Ink);                    // wink
            m.Box(new Vector3(0.155f, 0.25f, 0.02f), new Vector3(0.01f, 0.012f, 0.07f), Paint(0.5f, 0.22f, 0.2f), Rot(-18, 0, 0)); // smirk
            return m.ToMesh("Ink_HeroGambler");
        }

        // ------------------------------------------------------------------ the Bulwark

        /// <summary>A stocky cricket keeper: helmet with a grille, padded body in the hero colour, a big round shield and a bat.</summary>
        public static Mesh Bulwark()
        {
            var m = new InkMesh();
            var pad = Paint(0.95f, 0.94f, 0.9f);
            Legs(m, -0.2f, 0.3f, 0.105f, pad);                                                                   // leg pads
            Feet(m, 0.06f, 0.32f, 0.11f, Paint(0.2f, 0.18f, 0.18f));                                             // boots
            m.SetLimb(InkMesh.LegL, -0.2f);
            m.Box(new Vector3(0.1f, -0.34f, -0.15f), new Vector3(0.03f, 0.22f, 0.13f), pad);                    // pad straps (front plate)
            m.SetLimb(InkMesh.LegR, -0.2f);
            m.Box(new Vector3(0.1f, -0.34f, 0.15f), new Vector3(0.03f, 0.22f, 0.13f), pad);
            m.Body();
            m.Ellipsoid(new Vector3(0f, -0.02f, 0f), new Vector3(0.27f, 0.25f, 0.32f), Tint, 2);              // padded body
            m.Box(new Vector3(0.24f, 0.0f, 0f), new Vector3(0.05f, 0.28f, 0.3f), TintLight(0.4f));             // chest guard
            for (int k = -1; k <= 1; k++) m.Box(new Vector3(0.27f, k * 0.08f, 0f), new Vector3(0.012f, 0.012f, 0.28f), TintDark(0.6f));
            for (int s = -1; s <= 1; s += 2)
                m.Ellipsoid(new Vector3(0f, 0.17f, s * 0.3f), new Vector3(0.14f, 0.1f, 0.12f), TintDark(0.75f), 1); // shoulder pads
            // Left: the round shield in front. Right: the bat over the shoulder.
            Arm(m, new Vector3(0.02f, 0.12f, -0.34f), new Vector3(0.24f, 0.0f, -0.3f), 0.08f, TintDark(0.8f), Paint(0.9f, 0.88f, 0.84f));
            m.Cylinder(new Vector3(0.3f, -0.02f, -0.24f), new Vector3(0.35f, -0.02f, -0.24f), 0.23f, 0.23f, Tint, 18);   // shield
            m.Cylinder(new Vector3(0.28f, -0.02f, -0.24f), new Vector3(0.302f, -0.02f, -0.24f), 0.26f, 0.26f, Gold, 18);  // rim (behind)
            m.Cylinder(new Vector3(0.35f, -0.02f, -0.24f), new Vector3(0.365f, -0.02f, -0.24f), 0.1f, 0.1f, White, 14);   // boss
            m.Sphere(new Vector3(0.37f, -0.02f, -0.24f), 0.03f, Red, 1);
            Arm(m, new Vector3(0.02f, 0.12f, 0.34f), new Vector3(0.1f, 0.2f, 0.3f), 0.08f, TintDark(0.8f), Paint(0.9f, 0.88f, 0.84f));
            m.SetLimb(InkMesh.ArmR, 0.12f);
            m.Box(new Vector3(-0.06f, 0.36f, 0.3f), new Vector3(0.05f, 0.34f, 0.11f), Paint(0.86f, 0.7f, 0.45f), Rot(0, 0, 38)); // bat blade
            m.Cylinder(new Vector3(0.08f, 0.2f, 0.3f), new Vector3(0.14f, 0.12f, 0.3f), 0.025f, 0.025f, Ink, 6);                 // grip
            m.Body();
            // Head in a helmet with a face grille.
            m.Sphere(new Vector3(0.03f, 0.3f, 0f), 0.15f, Skin);
            m.Ellipsoid(new Vector3(-0.01f, 0.35f, 0f), new Vector3(0.18f, 0.15f, 0.18f), TintDark(0.65f), 2);  // helmet
            m.Ellipsoid(new Vector3(0.14f, 0.43f, 0f), new Vector3(0.07f, 0.02f, 0.14f), TintDark(0.65f), 1);    // peak
            for (int k = 0; k < 3; k++)
                m.Box(new Vector3(0.19f, 0.32f - k * 0.05f, 0f), new Vector3(0.012f, 0.012f, 0.22f), Steel);   // grille bars
            m.Box(new Vector3(0.19f, 0.27f, 0f), new Vector3(0.012f, 0.13f, 0.012f), Steel);
            for (int s = -1; s <= 1; s += 2)
                m.Ellipsoid(new Vector3(0.16f, 0.32f, s * 0.05f), new Vector3(0.012f, 0.02f, 0.02f), Ink, 1);    // eyes behind the grille
            return m.ToMesh("Ink_HeroBulwark");
        }

        // ------------------------------------------------------------------ the Mimic

        /// <summary>A shape-shifter: hoodie with cat ears in the hero colour, a split happy / sad mask, and one goo arm.</summary>
        public static Mesh Mimic()
        {
            var m = new InkMesh();
            Legs(m, -0.18f, 0.18f, 0.055f, Paint(0.2f, 0.18f, 0.24f));
            Feet(m, 0.04f, 0.2f, 0.075f, Paint(0.9f, 0.88f, 0.92f));
            m.Ellipsoid(new Vector3(0f, -0.04f, 0f), new Vector3(0.19f, 0.22f, 0.21f), Tint, 2);              // hoodie
            m.Cylinder(new Vector3(0f, -0.26f, 0f), new Vector3(0f, -0.16f, 0f), 0.2f, 0.2f, TintDark(0.7f), 12); // hem
            m.Box(new Vector3(0.18f, -0.1f, 0f), new Vector3(0.03f, 0.08f, 0.18f), TintDark(0.75f));            // pocket
            for (int s = -1; s <= 1; s += 2)
                m.Cylinder(new Vector3(0.16f, 0.14f, s * 0.04f), new Vector3(0.2f, 0.0f, s * 0.05f), 0.01f, 0.01f, White, 4); // drawstrings
            // Right: a normal sleeve. Left: a stretchy goo arm, mid-morph.
            Arm(m, new Vector3(0.0f, 0.12f, 0.2f), new Vector3(0.12f, -0.12f, 0.24f), 0.05f, TintDark(0.85f), Skin);
            m.SetLimb(InkMesh.ArmL, 0.12f);
            var goo = TintLight(0.45f);
            m.Ellipsoid(new Vector3(0.04f, 0.06f, -0.22f), new Vector3(0.07f, 0.1f, 0.07f), goo, 2, null, 0.12f, 3);
            m.Ellipsoid(new Vector3(0.14f, 0.0f, -0.26f), new Vector3(0.08f, 0.07f, 0.07f), goo, 2, null, 0.15f, 5);
            m.Ellipsoid(new Vector3(0.24f, 0.02f, -0.28f), new Vector3(0.09f, 0.08f, 0.08f), goo, 2, null, 0.2f, 8);   // goo fist
            for (int k = 0; k < 3; k++)
                m.Sphere(new Vector3(0.3f, 0.06f - k * 0.04f, -0.24f - k * 0.03f), 0.022f, goo, 1);                       // drips
            m.Body();
            // Head in the hood, cat ears on top, the split mask in front.
            m.Ellipsoid(new Vector3(-0.02f, 0.28f, 0f), new Vector3(0.17f, 0.17f, 0.17f), TintDark(0.85f), 2);  // hood
            for (int s = -1; s <= 1; s += 2)
                m.Cylinder(new Vector3(-0.02f, 0.4f, s * 0.09f), new Vector3(0.0f, 0.53f, s * 0.12f), 0.06f, 0.0f, TintDark(0.85f), 4); // cat ears
            m.Sphere(new Vector3(0.05f, 0.27f, 0f), 0.13f, Skin);
            var mask = Paint(0.97f, 0.96f, 0.95f);
            var maskDark = Paint(0.18f, 0.14f, 0.22f);
            m.Ellipsoid(new Vector3(0.14f, 0.28f, -0.045f), new Vector3(0.05f, 0.12f, 0.06f), mask, 2);        // happy half
            m.Ellipsoid(new Vector3(0.14f, 0.28f, 0.045f), new Vector3(0.05f, 0.12f, 0.06f), maskDark, 2);    // sad half
            m.Ellipsoid(new Vector3(0.188f, 0.31f, -0.055f), new Vector3(0.01f, 0.018f, 0.025f), Ink, 1, Rot(-20, 0, 0));
            m.Ellipsoid(new Vector3(0.188f, 0.31f, 0.055f), new Vector3(0.01f, 0.018f, 0.025f), Paint(0.75f, 0.55f, 1f), 1, Rot(20, 0, 0)); // glowing eye
            m.Box(new Vector3(0.19f, 0.22f, -0.04f), new Vector3(0.01f, 0.012f, 0.05f), Ink, Rot(25, 0, 0));     // smile
            m.Box(new Vector3(0.19f, 0.22f, 0.04f), new Vector3(0.01f, 0.012f, 0.05f), mask, Rot(25, 0, 0));     // frown
            return m.ToMesh("Ink_HeroMimic");
        }
    }
}
