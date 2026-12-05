using UnityEngine;

namespace DiceMania.Presentation
{
    /// <summary>
    /// The enemy cast: zombies, creepy dolls, school bullies, judgmental uncles and aunties, betrayers and exes (original
    /// designs). Same rules as the rest of <see cref="InkModels"/>: a unit box, feet at y = -0.5, facing +x; vertex alpha 1 =
    /// takes the enemy's colour from the Enemies sheet (their clothes), 0 = fixed paint (skin, hair, eyes).
    /// </summary>
    public static partial class InkModels
    {
        static readonly Color ZombieSkin = Paint(0.6f, 0.73f, 0.47f);
        static readonly Color ZombieSkinDark = Paint(0.43f, 0.56f, 0.35f);
        static readonly Color Pants = Paint(0.28f, 0.27f, 0.34f);
        static readonly Color Shoe = Paint(0.24f, 0.19f, 0.17f);
        static readonly Color Grey = Paint(0.62f, 0.6f, 0.58f);
        static readonly Color Steel = Paint(0.86f, 0.88f, 0.9f);

        /// <summary>Hip height of the last <see cref="Legs"/> call: <see cref="Feet"/> swing with the legs from there.</summary>
        static float hipY = -0.2f;

        static void Legs(InkMesh m, float top, float gap, float r, Color c)
        {
            hipY = top;
            for (int s = -1; s <= 1; s += 2)
            {
                m.SetLimb(s < 0 ? InkMesh.LegL : InkMesh.LegR, top);
                m.Cylinder(new Vector3(0.02f, -0.46f, s * gap * 0.5f), new Vector3(0f, top, s * gap * 0.5f), r, r * 1.1f, c, 8);
            }
            m.Body();
        }

        static void Arm(InkMesh m, Vector3 shoulder, Vector3 hand, float r, Color sleeve, Color skin)
        {
            m.SetLimb(shoulder.z < 0f ? InkMesh.ArmL : InkMesh.ArmR, shoulder.y);
            m.Cylinder(shoulder, Vector3.Lerp(shoulder, hand, 0.82f), r, r * 0.85f, sleeve, 8);
            m.Sphere(hand, r * 0.95f, skin, 1);
            m.Body();
        }

        static void Glasses(InkMesh m, float x, float y, float gap, float r)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ellipsoid(new Vector3(x, y, s * gap * 0.5f), new Vector3(0.012f, r, r), Paint(0.85f, 0.92f, 0.95f), 1);
                m.Ellipsoid(new Vector3(x + 0.006f, y, s * gap * 0.5f), new Vector3(0.008f, r * 0.35f, r * 0.35f), Ink, 1);
            }
            m.Box(new Vector3(x, y + r * 0.2f, 0f), new Vector3(0.012f, 0.012f, gap - r * 1.6f), Ink);
        }

        // ------------------------------------------------------------------ zombies

        /// <summary>
        /// A shambling zombie, arms out in front. kind 0 = regular, 1 = bloated (big bare belly), 2 = hulking giant (huge
        /// shoulders, small head).
        /// </summary>
        public static Mesh Zombie(int kind = 0)
        {
            var m = new InkMesh();
            bool bloated = kind == 1, hulk = kind == 2;
            float bw = bloated ? 0.34f : hulk ? 0.3f : 0.21f;
            Legs(m, -0.12f, 0.24f, hulk ? 0.1f : 0.075f, Pants);
            Feet(m, 0.05f, 0.28f, 0.09f, Shoe);
            m.Ellipsoid(new Vector3(0f, hulk ? 0.03f : 0f, 0f), new Vector3(bw * 0.95f, hulk ? 0.28f : 0.24f, bw + 0.03f), Tint, 2, null, 0.06f, 5); // torn shirt
            m.Box(new Vector3(bw * 0.8f, -0.12f, 0.06f), new Vector3(0.06f, 0.1f, 0.08f), TintDark(0.55f), Rot(0, 0, 20));        // rip
            m.Box(new Vector3(bw * 0.75f, 0.06f, -0.08f), new Vector3(0.05f, 0.06f, 0.1f), ZombieSkin, Rot(20, 0, 0));           // skin through a hole
            if (bloated)
            {
                m.Ellipsoid(new Vector3(0.14f, -0.07f, 0f), new Vector3(0.26f, 0.21f, 0.28f), ZombieSkin, 2, null, 0.05f, 9);   // belly
                m.Box(new Vector3(0.39f, -0.05f, 0f), new Vector3(0.02f, 0.2f, 0.015f), ZombieSkinDark);                         // stitches
                for (int k = -2; k <= 2; k++) m.Box(new Vector3(0.395f, -0.05f + k * 0.04f, 0f), new Vector3(0.015f, 0.012f, 0.06f), Ink);
            }
            if (hulk)
                for (int s = -1; s <= 1; s += 2)
                    m.Ellipsoid(new Vector3(0f, 0.2f, s * 0.27f), new Vector3(0.17f, 0.14f, 0.15f), TintDark(0.8f), 2, null, 0.05f, 2 + s); // shoulders
            float sh = hulk ? 0.36f : bw + 0.05f;
            for (int s = -1; s <= 1; s += 2)
                Arm(m, new Vector3(0.02f, hulk ? 0.2f : 0.14f, s * sh), new Vector3(0.43f, (hulk ? 0.12f : 0.1f) + s * 0.03f, s * (sh - 0.06f)),
                    hulk ? 0.085f : 0.058f, TintDark(0.82f), ZombieSkin);
            float hy = hulk ? 0.36f : 0.31f, hr = hulk ? 0.13f : 0.165f;
            m.Ellipsoid(new Vector3(0.05f, hy, 0.03f), new Vector3(hr, hr * 1.05f, hr), ZombieSkin, 2, Rot(12, 0, -8), 0.04f, 7); // head, lolling
            m.Ellipsoid(new Vector3(-0.02f, hy + hr * 0.75f, 0.0f), new Vector3(hr * 0.6f, 0.04f, hr * 0.5f), Hair, 1, Rot(0, 0, 10)); // patchy hair
            m.Ellipsoid(new Vector3(0.05f + hr * 0.92f, hy + 0.02f, 0.08f), new Vector3(0.02f, 0.045f, 0.045f), White, 1);    // big eye
            m.Ellipsoid(new Vector3(0.06f + hr * 0.98f, hy + 0.015f, 0.085f), new Vector3(0.01f, 0.015f, 0.015f), Ink, 1);
            for (int s = -1; s <= 1; s += 2)
                m.Box(new Vector3(0.05f + hr * 0.95f, hy + 0.02f, -0.06f), new Vector3(0.01f, 0.012f, 0.06f), Ink, Rot(s * 45f, 0, 0)); // X eye
            m.Box(new Vector3(0.05f + hr * 0.93f, hy - hr * 0.5f, 0.01f), new Vector3(0.012f, 0.02f, 0.1f), Paint(0.35f, 0.15f, 0.15f)); // mouth
            return m.ToMesh(kind == 1 ? "Ink_ZombieBloated" : kind == 2 ? "Ink_ZombieGiant" : "Ink_Zombie");
        }

        // ------------------------------------------------------------------ dolls

        /// <summary>A creepy rag doll: big head, button eyes, stitched smile, yarn pigtails, dress in its colour. cursed = cracked, glowing eyes, a needle.</summary>
        public static Mesh Doll(bool cursed = false)
        {
            var m = new InkMesh();
            var porcelain = cursed ? Paint(0.9f, 0.86f, 0.82f) : Paint(0.97f, 0.88f, 0.8f);
            var yarn = cursed ? Paint(0.25f, 0.2f, 0.25f) : Paint(0.85f, 0.32f, 0.22f);
            for (int s = -1; s <= 1; s += 2)
            {
                m.Cylinder(new Vector3(0.0f, -0.48f, s * 0.08f), new Vector3(0.0f, -0.26f, s * 0.08f), 0.035f, 0.035f, White, 6); // stocking legs
                m.Ellipsoid(new Vector3(0.03f, -0.47f, s * 0.08f), new Vector3(0.06f, 0.035f, 0.045f), Ink, 1);                 // shoes
            }
            m.Cylinder(new Vector3(0, -0.3f, 0), new Vector3(0, -0.02f, 0), 0.26f, 0.12f, Tint, 12);                      // dress
            m.Cylinder(new Vector3(0, -0.31f, 0), new Vector3(0, -0.28f, 0), 0.265f, 0.25f, White, 12);                   // lace hem
            m.Box(new Vector3(0.11f, -0.1f, 0f), new Vector3(0.02f, 0.14f, 0.12f), TintLight(0.6f), Rot(0, 0, -20));      // apron
            for (int s = -1; s <= 1; s += 2)
                Arm(m, new Vector3(0.0f, -0.04f, s * 0.12f), new Vector3(0.1f, -0.2f, s * 0.22f), 0.035f, Tint, porcelain);
            m.Sphere(new Vector3(0.02f, 0.2f, 0f), 0.24f, porcelain);                                                     // big head
            m.Ellipsoid(new Vector3(-0.03f, 0.3f, 0f), new Vector3(0.24f, 0.16f, 0.25f), yarn, 2, null, 0.08f, 4);        // yarn hair
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ellipsoid(new Vector3(-0.04f, 0.14f, s * 0.27f), new Vector3(0.07f, 0.13f, 0.07f), yarn, 1, null, 0.1f, 6 + s); // pigtails
                m.Ellipsoid(new Vector3(0.0f, 0.27f, s * 0.25f), new Vector3(0.04f, 0.05f, 0.03f), Tint, 1);                     // bows
                var eye = cursed ? Paint(0.95f, 0.15f, 0.12f) : Ink;
                m.Cylinder(new Vector3(0.22f, 0.21f, s * 0.09f), new Vector3(0.26f, 0.21f, s * 0.09f), 0.05f, 0.05f, eye, 10); // button eyes
                m.Box(new Vector3(0.265f, 0.21f, s * 0.09f), new Vector3(0.01f, 0.012f, 0.05f), White, Rot(s * 45f, 0, 0));    // thread
                m.Ellipsoid(new Vector3(0.21f, 0.12f, s * 0.13f), new Vector3(0.01f, 0.025f, 0.035f), Paint(0.95f, 0.55f, 0.55f), 1); // blush
            }
            m.Box(new Vector3(0.245f, 0.08f, 0f), new Vector3(0.012f, 0.012f, 0.16f), Paint(0.55f, 0.15f, 0.15f));       // stitched smile
            for (int k = -2; k <= 2; k++) m.Box(new Vector3(0.25f, 0.08f, k * 0.035f), new Vector3(0.01f, 0.04f, 0.008f), Ink);
            if (cursed)
            {
                m.Box(new Vector3(0.18f, 0.3f, -0.08f), new Vector3(0.01f, 0.12f, 0.012f), Ink, Rot(25, 0, 0));            // crack
                m.Box(new Vector3(0.2f, 0.25f, -0.11f), new Vector3(0.01f, 0.06f, 0.012f), Ink, Rot(-30, 0, 0));
                m.Cylinder(new Vector3(0.08f, -0.22f, 0.24f), new Vector3(0.38f, 0.08f, 0.26f), 0.012f, 0.004f, Steel, 6);  // needle
            }
            return m.ToMesh(cursed ? "Ink_DollCursed" : "Ink_Doll");
        }

        // ------------------------------------------------------------------ school bullies

        /// <summary>A school bully: broad shoulders, cap on backwards, jacket in its colour, fists up. senior = bigger, taller, letter jacket.</summary>
        public static Mesh Bully(bool senior = false)
        {
            var m = new InkMesh();
            float w = senior ? 0.3f : 0.25f;
            Legs(m, -0.14f, 0.26f, senior ? 0.09f : 0.08f, Paint(0.22f, 0.3f, 0.5f));                                      // jeans
            Feet(m, 0.05f, 0.3f, 0.1f, Paint(0.92f, 0.92f, 0.9f));                                                       // sneakers
            m.Ellipsoid(new Vector3(0f, 0.02f, 0f), new Vector3(w * 0.85f, 0.25f, w + 0.04f), Tint, 2);                      // jacket
            m.Box(new Vector3(w * 0.82f, 0.0f, 0f), new Vector3(0.02f, 0.36f, 0.12f), White);                              // t-shirt
            if (senior)
            {
                m.Box(new Vector3(w * 0.78f, 0.08f, 0.13f), new Vector3(0.02f, 0.12f, 0.08f), Gold);                       // letter
                for (int s = -1; s <= 1; s += 2)
                    m.Cylinder(new Vector3(0.0f, 0.12f, s * (w + 0.06f)), new Vector3(0.0f, -0.05f, s * (w + 0.09f)), 0.09f, 0.085f, White, 8); // sleeve stripes
            }
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ellipsoid(new Vector3(0f, 0.17f, s * (w + 0.02f)), new Vector3(0.12f, 0.1f, 0.11f), TintDark(0.85f), 1); // shoulders
                Arm(m, new Vector3(0.02f, 0.14f, s * (w + 0.06f)), new Vector3(0.3f, 0.06f, s * (w - 0.04f)), 0.07f, TintDark(0.85f), Skin);
                m.Sphere(new Vector3(0.33f, 0.07f, s * (w - 0.04f)), 0.085f, Skin, 1);                                      // fists
            }
            m.Sphere(new Vector3(0.03f, 0.33f, 0f), 0.15f, Skin);                                                          // head
            m.Box(new Vector3(0.14f, 0.24f, 0f), new Vector3(0.08f, 0.08f, 0.2f), Skin);                                    // square jaw
            m.Ellipsoid(new Vector3(-0.0f, 0.42f, 0f), new Vector3(0.16f, 0.08f, 0.16f), TintDark(0.6f), 1);               // cap
            m.Ellipsoid(new Vector3(-0.17f, 0.41f, 0f), new Vector3(0.1f, 0.02f, 0.1f), TintDark(0.6f), 1);                // brim, backwards
            for (int s = -1; s <= 1; s += 2)
            {
                m.Ellipsoid(new Vector3(0.17f, 0.35f, s * 0.06f), new Vector3(0.012f, 0.018f, 0.022f), Ink, 1);
                m.Box(new Vector3(0.175f, 0.385f, s * 0.06f), new Vector3(0.012f, 0.014f, 0.06f), Ink, Rot(s * 20f, 0, 0)); // mean brows
            }
            m.Box(new Vector3(0.185f, 0.25f, 0.03f), new Vector3(0.012f, 0.014f, 0.08f), Paint(0.5f, 0.2f, 0.2f), Rot(-12, 0, 0)); // smirk
            return m.ToMesh(senior ? "Ink_BullySenior" : "Ink_Bully");
        }

        // ------------------------------------------------------------------ judgmental uncles

        /// <summary>
        /// A judgmental uncle: pot belly in a long panjabi (its colour), bald with side hair, thick moustache, glasses, one
        /// finger raised. kind 1 = the lecturing uncle with a rolled newspaper and a cap.
        /// </summary>
        public static Mesh Uncle(int kind = 0)
        {
            var m = new InkMesh();
            Legs(m, -0.3f, 0.22f, 0.07f, White);                                                                            // pyjama
            Feet(m, 0.05f, 0.26f, 0.09f, Paint(0.4f, 0.28f, 0.2f));                                                       // sandals
            m.Cylinder(new Vector3(0, -0.36f, 0), new Vector3(0, 0.12f, 0), 0.29f, 0.24f, Tint, 14);                       // long panjabi
            m.Ellipsoid(new Vector3(0.08f, -0.06f, 0f), new Vector3(0.28f, 0.25f, 0.28f), Tint, 2);                        // pot belly
            m.Box(new Vector3(0.33f, 0.04f, 0f), new Vector3(0.02f, 0.18f, 0.05f), TintLight(0.6f));                       // placket
            for (int k = 0; k < 3; k++) m.Sphere(new Vector3(0.345f, 0.1f - k * 0.05f, 0f), 0.012f, Gold, 1);
            // One hand on the belly, the other raised with a wagging finger (or a rolled newspaper).
            Arm(m, new Vector3(0.0f, 0.12f, -0.26f), new Vector3(0.26f, -0.06f, -0.2f), 0.06f, TintDark(0.85f), Skin);
            Arm(m, new Vector3(0.0f, 0.12f, 0.26f), new Vector3(0.2f, 0.36f, 0.3f), 0.06f, TintDark(0.85f), Skin);
            if (kind == 1)
                m.Cylinder(new Vector3(0.2f, 0.3f, 0.3f), new Vector3(0.32f, 0.5f, 0.3f), 0.04f, 0.04f, Paint(0.9f, 0.88f, 0.82f), 8); // newspaper
            else
                m.Cylinder(new Vector3(0.2f, 0.38f, 0.3f), new Vector3(0.22f, 0.47f, 0.3f), 0.018f, 0.014f, Skin, 6);   // finger
            m.Sphere(new Vector3(0.03f, 0.3f, 0f), 0.16f, Skin);                                                           // head
            if (kind == 1)
            {
                m.Cylinder(new Vector3(0.02f, 0.38f, 0f), new Vector3(0.02f, 0.46f, 0f), 0.15f, 0.14f, White, 12);         // prayer cap
            }
            else
            {
                for (int s = -1; s <= 1; s += 2)
                    m.Ellipsoid(new Vector3(-0.04f, 0.31f, s * 0.14f), new Vector3(0.08f, 0.06f, 0.04f), Grey, 1);          // side hair
                m.Ellipsoid(new Vector3(0.06f, 0.44f, 0.0f), new Vector3(0.06f, 0.015f, 0.08f), Paint(1f, 0.95f, 0.85f), 1); // bald shine
            }
            Glasses(m, 0.18f, 0.32f, 0.12f, 0.04f);
            m.Ellipsoid(new Vector3(0.18f, 0.25f, 0f), new Vector3(0.03f, 0.03f, 0.1f), kind == 1 ? Grey : Hair, 1);        // moustache
            m.Box(new Vector3(0.185f, 0.38f, 0f), new Vector3(0.012f, 0.014f, 0.14f), Ink, Rot(0, 0, -15));                 // one raised brow line
            m.Box(new Vector3(0.18f, 0.21f, 0f), new Vector3(0.01f, 0.012f, 0.05f), Paint(0.5f, 0.25f, 0.2f));               // disapproving mouth
            return m.ToMesh(kind == 1 ? "Ink_UncleLecture" : "Ink_Uncle");
        }

        // ------------------------------------------------------------------ judgmental aunties

        /// <summary>
        /// A gossiping aunty in a sari (its colour), hair in a bun, glasses, a big handbag; one hand cupped at her mouth.
        /// kind 1 = the nosy aunty with a cup of tea and binoculars round her neck.
        /// </summary>
        public static Mesh Aunty(int kind = 0)
        {
            var m = new InkMesh();
            m.Cylinder(new Vector3(0, -0.5f, 0), new Vector3(0, 0.0f, 0), 0.32f, 0.2f, Tint, 16);                          // sari
            m.Cylinder(new Vector3(0, -0.48f, 0), new Vector3(0, -0.43f, 0), 0.322f, 0.31f, Gold, 16);                     // border
            m.Ellipsoid(new Vector3(0.02f, 0.04f, 0f), new Vector3(0.2f, 0.17f, 0.22f), TintDark(0.78f));                 // blouse
            m.Box(new Vector3(0.06f, -0.1f, 0.02f), new Vector3(0.05f, 0.6f, 0.12f), TintLight(0.55f), Rot(26f, 0, 0));    // drape
            m.Box(new Vector3(0.0f, -0.12f, -0.3f), new Vector3(0.18f, 0.16f, 0.08f), Paint(0.55f, 0.3f, 0.22f));         // handbag
            m.Cylinder(new Vector3(0.0f, 0.12f, -0.22f), new Vector3(0.0f, -0.04f, -0.3f), 0.012f, 0.012f, Paint(0.4f, 0.22f, 0.16f), 6); // strap
            Arm(m, new Vector3(0.0f, 0.1f, -0.22f), new Vector3(0.1f, -0.06f, -0.26f), 0.05f, Skin, Skin);
            if (kind == 1)
            {
                Arm(m, new Vector3(0.0f, 0.1f, 0.22f), new Vector3(0.22f, 0.06f, 0.2f), 0.05f, Skin, Skin);
                m.Cylinder(new Vector3(0.26f, 0.06f, 0.2f), new Vector3(0.26f, 0.14f, 0.2f), 0.04f, 0.05f, White, 10);     // tea cup
                m.Cylinder(new Vector3(0.26f, 0.135f, 0.2f), new Vector3(0.26f, 0.14f, 0.2f), 0.045f, 0.045f, Paint(0.6f, 0.4f, 0.25f), 10);
                for (int s = -1; s <= 1; s += 2)
                    m.Cylinder(new Vector3(0.19f, 0.06f, s * 0.04f), new Vector3(0.25f, 0.06f, s * 0.04f), 0.03f, 0.03f, Ink, 8); // binoculars
            }
            else
                Arm(m, new Vector3(0.0f, 0.1f, 0.22f), new Vector3(0.17f, 0.24f, 0.12f), 0.05f, Skin, Skin);              // hand at mouth (whisper)
            m.Sphere(new Vector3(0.02f, 0.29f, 0f), 0.15f, Skin);
            m.Ellipsoid(new Vector3(-0.03f, 0.34f, 0f), new Vector3(0.155f, 0.11f, 0.16f), Hair);
            m.Sphere(new Vector3(-0.16f, 0.37f, 0f), 0.08f, Hair, 1);                                                     // bun
            m.Ellipsoid(new Vector3(0.165f, 0.335f, 0f), new Vector3(0.008f, 0.014f, 0.014f), Red, 1);                     // bindi
            Glasses(m, 0.165f, 0.29f, 0.11f, 0.035f);
            for (int s = -1; s <= 1; s += 2)
                m.Box(new Vector3(0.17f, 0.335f, s * 0.055f), new Vector3(0.01f, 0.012f, 0.05f), Ink, Rot(s * -15f, 0, 0)); // raised brows
            m.Ellipsoid(new Vector3(0.165f, 0.22f, 0.01f), new Vector3(0.01f, 0.018f, 0.018f), Paint(0.75f, 0.25f, 0.3f), 1); // pursed lips
            m.Sphere(new Vector3(0.08f, 0.2f, 0.15f), 0.02f, Gold, 1);                                                    // earring
            return m.ToMesh(kind == 1 ? "Ink_AuntyNosy" : "Ink_Aunty");
        }

        // ------------------------------------------------------------------ betrayers

        /// <summary>
        /// A betrayer: a hooded cloak (its colour), a fake smile, a knife held behind the back. twoFaced = the backstabber:
        /// a knife in each hand and a half-mask.
        /// </summary>
        public static Mesh Betrayer(bool twoFaced = false)
        {
            var m = new InkMesh();
            Feet(m, 0.04f, 0.22f, 0.08f, Shoe);
            m.Cylinder(new Vector3(0, -0.48f, 0), new Vector3(0, 0.18f, 0), 0.27f, 0.15f, Tint, 14);                       // cloak
            m.Box(new Vector3(0.18f, -0.15f, 0f), new Vector3(0.02f, 0.5f, 0.05f), TintDark(0.6f), Rot(0, 0, -8));         // opening
            m.Ellipsoid(new Vector3(-0.01f, 0.3f, 0f), new Vector3(0.18f, 0.2f, 0.18f), TintDark(0.82f), 2);               // hood
            m.Ellipsoid(new Vector3(0.07f, 0.28f, 0f), new Vector3(0.12f, 0.14f, 0.13f), Skin);                             // face
            m.Ellipsoid(new Vector3(0.12f, 0.36f, 0f), new Vector3(0.06f, 0.035f, 0.13f), TintDark(0.5f), 1);              // hood shadow
            for (int s = -1; s <= 1; s += 2)
                m.Box(new Vector3(0.19f, 0.3f, s * 0.05f), new Vector3(0.01f, 0.012f, 0.045f), Ink, Rot(s * -12f, 0, 0));  // narrowed eyes
            m.Box(new Vector3(0.19f, 0.22f, 0f), new Vector3(0.01f, 0.012f, 0.1f), Paint(0.5f, 0.2f, 0.2f), Rot(10, 0, 0)); // sly grin
            if (twoFaced)
            {
                m.Ellipsoid(new Vector3(0.12f, 0.3f, -0.06f), new Vector3(0.08f, 0.1f, 0.06f), White, 1);                  // smiling half-mask
                m.Box(new Vector3(0.2f, 0.25f, -0.06f), new Vector3(0.01f, 0.012f, 0.04f), Ink, Rot(-30, 0, 0));
            }
            // A knife behind the back (and one in front for the backstabber).
            Arm(m, new Vector3(0.0f, 0.08f, -0.18f), new Vector3(-0.2f, -0.08f, -0.14f), 0.045f, TintDark(0.82f), Skin);
            m.Box(new Vector3(-0.25f, 0.0f, -0.14f), new Vector3(0.025f, 0.18f, 0.035f), Steel, Rot(0, 0, 18));
            Arm(m, new Vector3(0.0f, 0.08f, 0.18f), new Vector3(0.16f, -0.02f, 0.18f), 0.045f, TintDark(0.82f), Skin);
            if (twoFaced) m.Box(new Vector3(0.24f, 0.02f, 0.18f), new Vector3(0.18f, 0.025f, 0.035f), Steel, Rot(0, 0, 10));
            else m.Sphere(new Vector3(0.2f, 0.0f, 0.18f), 0.03f, Paint(0.95f, 0.85f, 0.4f), 1);                        // a "gift"
            return m.ToMesh(twoFaced ? "Ink_Backstabber" : "Ink_Betrayer");
        }

        // ------------------------------------------------------------------ exes

        /// <summary>
        /// An ex: dressed up (its colour), sunglasses, phone held up, a broken-heart badge. toxic = arms crossed, a cracked
        /// heart floating over the head.
        /// </summary>
        public static Mesh Ex(bool toxic = false)
        {
            var m = new InkMesh();
            Legs(m, -0.12f, 0.2f, 0.065f, Paint(0.18f, 0.18f, 0.22f));
            Feet(m, 0.05f, 0.24f, 0.08f, Paint(0.15f, 0.12f, 0.12f));
            m.Ellipsoid(new Vector3(0f, 0.02f, 0f), new Vector3(0.18f, 0.22f, 0.21f), Tint, 2);                            // top
            m.Box(new Vector3(0.0f, -0.16f, 0f), new Vector3(0.34f, 0.06f, 0.4f), TintDark(0.7f));                         // belt
            var heart = Paint(0.92f, 0.25f, 0.35f);
            m.Sphere(new Vector3(0.17f, 0.07f, 0.06f), 0.035f, heart, 1);                                                  // broken-heart badge
            m.Box(new Vector3(0.2f, 0.07f, 0.06f), new Vector3(0.01f, 0.07f, 0.008f), Ink, Rot(15, 0, 0));
            if (toxic)
            {
                for (int s = -1; s <= 1; s += 2)
                    m.Cylinder(new Vector3(0.0f, 0.12f, s * 0.22f), new Vector3(0.17f, 0.02f, -s * 0.12f), 0.05f, 0.045f, TintDark(0.82f), 8); // crossed arms
                m.Sphere(new Vector3(0.04f, 0.47f, -0.07f), 0.045f, Paint(0.5f, 0.85f, 0.3f), 1);                         // cracked heart
                m.Sphere(new Vector3(0.04f, 0.47f, 0.0f), 0.045f, Paint(0.5f, 0.85f, 0.3f), 1);
                m.Cylinder(new Vector3(0.04f, 0.45f, -0.035f), new Vector3(0.04f, 0.38f, -0.035f), 0.07f, 0.0f, Paint(0.5f, 0.85f, 0.3f), 8);
            }
            else
            {
                Arm(m, new Vector3(0.0f, 0.12f, -0.21f), new Vector3(0.04f, -0.1f, -0.25f), 0.05f, TintDark(0.82f), Skin);
                Arm(m, new Vector3(0.0f, 0.12f, 0.21f), new Vector3(0.18f, 0.22f, 0.22f), 0.05f, TintDark(0.82f), Skin);
                m.Box(new Vector3(0.2f, 0.28f, 0.22f), new Vector3(0.02f, 0.14f, 0.07f), Ink);                             // phone
                m.Box(new Vector3(0.212f, 0.28f, 0.22f), new Vector3(0.006f, 0.11f, 0.055f), Paint(0.5f, 0.75f, 0.95f));
            }
            m.Sphere(new Vector3(0.03f, 0.3f, 0f), 0.15f, Skin);
            m.Ellipsoid(new Vector3(-0.04f, 0.33f, 0f), new Vector3(0.16f, 0.15f, 0.165f), Paint(0.35f, 0.2f, 0.12f), 2, null, 0.05f, 3); // styled hair
            m.Ellipsoid(new Vector3(0.12f, 0.41f, 0.05f), new Vector3(0.07f, 0.05f, 0.12f), Paint(0.35f, 0.2f, 0.12f), 1, Rot(0, 0, -25)); // quiff
            for (int s = -1; s <= 1; s += 2)
                m.Ellipsoid(new Vector3(0.165f, 0.31f, s * 0.055f), new Vector3(0.015f, 0.035f, 0.045f), Ink, 1);           // sunglasses
            m.Box(new Vector3(0.17f, 0.32f, 0f), new Vector3(0.01f, 0.01f, 0.06f), Ink);
            m.Box(new Vector3(0.17f, 0.22f, 0.02f), new Vector3(0.01f, 0.012f, 0.07f), Paint(0.75f, 0.3f, 0.35f), Rot(-15, 0, 0)); // smug mouth
            return m.ToMesh(toxic ? "Ink_ExToxic" : "Ink_Ex");
        }
    }
}
