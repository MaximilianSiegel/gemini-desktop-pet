using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

/// <summary>
/// Generates authentic 24-frame high-FPS anime run cycles based on classical
/// 8-keyframe animation mechanics (Contact -> Down -> Passing -> Up/Flight -> Mirror),
/// interpolated with periodic Catmull-Rom splines:
///   - Separate upright HEAD (counter-rotated at neck so eyes always look straight ahead!)
///   - Subtle athletic TORSO lean (-7 deg, zero face-planting or wild rocking!)
///   - Bent-elbow PUMPING ARMS (upper arm + bent forearm swinging opposite to legs)
///   - Articulated LEGS (hip + knee) following real Contact / Down / Passing / Flight curves
///   - Gentle trailing hair & cat tail wave
/// </summary>
public class AnimationSheetGenerator
{
    private struct RunKeyframe
    {
        public double FrontThighDeg;
        public double FrontKneeDeg;   // Positive = bends shin backward (natural knee flexion)
        public double BackThighDeg;
        public double BackKneeDeg;
        public double NearArmDeg;     // Swings opposite to front leg
        public double FarArmDeg;      // Swings opposite to back leg
        public double BodyDropRatio;  // + = lower (Down/squash), - = higher (Up/flight)
        public double TorsoLeanDeg;   // Gentle forward lean (negative = lean left)
        public double HeadCounterDeg; // Keeps head level & looking straight ahead!
        public double SquashY;        // Subtle squash on Down, stretch on Up
    }

    private class RunRig
    {
        public double NeckXRatio;
        public double NeckYRatio;
        public double HipXRatio;
        public double HipYRatio;
        public double KneeYRatio;
        public double LegMinXRatio;
        public double LegMaxXRatio;
        public double TailCutoffXRatio;

        public double ShoulderXRatio;
        public double ShoulderYRatio;
        public double ElbowYRatio;
        public double ArmMinXRatio;
        public double ArmMaxXRatio;
        public double ArmMinYRatio;
        public double ArmMaxYRatio;

        public double HairStartXRatio;
        public double ForearmBendDeg;
        public double StrideScale;
        public double DropScalePx;
        public double WaveAmpPx;
    }

    private class KickRig
    {
        public double HipYRatio;
        public double MidXRatio;
        public double LeftLegMinXRatio;
        public double RightLegMaxXRatio;
    }

    // Classical 8-keyframe anime run cycle (facing LEFT):
    // 0: Contact  -> 1: Down (lowest/absorb) -> 2: Passing (drive) -> 3: Up/Flight (highest)
    // 4..7: Exact opposite stride (Front <-> Back legs & Near <-> Far arms swapped)
    private static readonly RunKeyframe[] RunKeys = new RunKeyframe[]
    {
        // 0: Contact (front foot reaching forward, back heel kicked up high!)
        new RunKeyframe { FrontThighDeg =  34, FrontKneeDeg = 16, BackThighDeg = -28, BackKneeDeg = 72, NearArmDeg = -30, FarArmDeg =  34, BodyDropRatio =  0.00, TorsoLeanDeg = -7.5, HeadCounterDeg = 7.0, SquashY = 1.00 },
        // 1: Down / Absorb (front knee deeply bent taking weight, lowest vertical point, subtle squash)
        new RunKeyframe { FrontThighDeg =  12, FrontKneeDeg = 38, BackThighDeg =  -4, BackKneeDeg = 78, NearArmDeg =  -8, FarArmDeg =  10, BodyDropRatio =  0.75, TorsoLeanDeg = -9.0, HeadCounterDeg = 8.5, SquashY = 0.96 },
        // 2: Passing / Drive (front pushes back under body, back knee drives forward & up!)
        new RunKeyframe { FrontThighDeg = -18, FrontKneeDeg = 14, BackThighDeg =  26, BackKneeDeg = 64, NearArmDeg =  18, FarArmDeg = -16, BodyDropRatio =  0.10, TorsoLeanDeg = -8.0, HeadCounterDeg = 7.5, SquashY = 1.01 },
        // 3: Up / Flight (front toe push-off extended back, leading knee high in front, airborne peak!)
        new RunKeyframe { FrontThighDeg = -38, FrontKneeDeg = 22, BackThighDeg =  44, BackKneeDeg = 46, NearArmDeg =  34, FarArmDeg = -32, BodyDropRatio = -0.95, TorsoLeanDeg = -7.0, HeadCounterDeg = 6.5, SquashY = 1.03 },
        // 4: Contact (Opposite leg forward)
        new RunKeyframe { FrontThighDeg = -28, FrontKneeDeg = 72, BackThighDeg =  34, BackKneeDeg = 16, NearArmDeg =  34, FarArmDeg = -30, BodyDropRatio =  0.00, TorsoLeanDeg = -7.5, HeadCounterDeg = 7.0, SquashY = 1.00 },
        // 5: Down / Absorb (Opposite)
        new RunKeyframe { FrontThighDeg =  -4, FrontKneeDeg = 78, BackThighDeg =  12, BackKneeDeg = 38, NearArmDeg =  10, FarArmDeg =  -8, BodyDropRatio =  0.75, TorsoLeanDeg = -9.0, HeadCounterDeg = 8.5, SquashY = 0.96 },
        // 6: Passing / Drive (Opposite)
        new RunKeyframe { FrontThighDeg =  26, FrontKneeDeg = 64, BackThighDeg = -18, BackKneeDeg = 14, NearArmDeg = -16, FarArmDeg =  18, BodyDropRatio =  0.10, TorsoLeanDeg = -8.0, HeadCounterDeg = 7.5, SquashY = 1.01 },
        // 7: Up / Flight (Opposite)
        new RunKeyframe { FrontThighDeg =  44, FrontKneeDeg = 46, BackThighDeg = -38, BackKneeDeg = 22, NearArmDeg = -32, FarArmDeg =  34, BodyDropRatio = -0.95, TorsoLeanDeg = -7.0, HeadCounterDeg = 6.5, SquashY = 1.03 }
    };

    public static int Main(string[] args)
    {
        if (args.Length < 1)
        {
            Console.WriteLine("Usage: AnimationSheetGenerator.exe <spritesDir> [previewDir]");
            return 1;
        }

        string spritesDir = args[0];
        string previewDir = args.Length >= 2 ? args[1] : "";

        RunRig chibiRun = new RunRig
        {
            NeckXRatio = 0.34,
            NeckYRatio = 0.36,
            HipXRatio = 0.34,
            HipYRatio = 0.61,
            KneeYRatio = 0.77,
            LegMinXRatio = 0.14,
            LegMaxXRatio = 0.53,
            TailCutoffXRatio = 0.45,

            ShoulderXRatio = 0.36,
            ShoulderYRatio = 0.42,
            ElbowYRatio = 0.50,
            ArmMinXRatio = 0.30,
            ArmMaxXRatio = 0.56,
            ArmMinYRatio = 0.41,
            ArmMaxYRatio = 0.61,

            HairStartXRatio = 0.44,
            ForearmBendDeg = 58.0,
            StrideScale = 0.95,
            DropScalePx = 11.0,
            WaveAmpPx = 3.6
        };

        RunRig normalRun = new RunRig
        {
            NeckXRatio = 0.33,
            NeckYRatio = 0.21,
            HipXRatio = 0.31,
            HipYRatio = 0.51,
            KneeYRatio = 0.70,
            LegMinXRatio = 0.13,
            LegMaxXRatio = 0.49,
            TailCutoffXRatio = 0.45,

            ShoulderXRatio = 0.34,
            ShoulderYRatio = 0.27,
            ElbowYRatio = 0.39,
            ArmMinXRatio = 0.22,
            ArmMaxXRatio = 0.42,
            ArmMinYRatio = 0.27,
            ArmMaxYRatio = 0.53,

            HairStartXRatio = 0.42,
            ForearmBendDeg = 62.0,
            StrideScale = 1.00,
            DropScalePx = 13.0,
            WaveAmpPx = 4.2
        };

        KickRig chibiKick = new KickRig
        {
            HipYRatio = 0.67,
            MidXRatio = 0.48,
            LeftLegMinXRatio = 0.24,
            RightLegMaxXRatio = 0.65
        };

        KickRig normalKick = new KickRig
        {
            HipYRatio = 0.56,
            MidXRatio = 0.525,
            LeftLegMinXRatio = 0.38,
            RightLegMaxXRatio = 0.69
        };

        GenerateRunSheet(
            Path.Combine(spritesDir, "chibi_side.png"),
            Path.Combine(spritesDir, "chibi_run_sheet.png"),
            24, 340, 360, chibiRun,
            string.IsNullOrEmpty(previewDir) ? "" : Path.Combine(previewDir, "preview_chibi_run.png"));

        GenerateRunSheet(
            Path.Combine(spritesDir, "normal_side.png"),
            Path.Combine(spritesDir, "normal_run_sheet.png"),
            24, 340, 440, normalRun,
            string.IsNullOrEmpty(previewDir) ? "" : Path.Combine(previewDir, "preview_normal_run.png"));

        GenerateKickSheet(
            Path.Combine(spritesDir, "chibi_drag.png"),
            Path.Combine(spritesDir, "chibi_kick_sheet.png"),
            16, 280, 340, chibiKick);

        GenerateKickSheet(
            Path.Combine(spritesDir, "normal_drag.png"),
            Path.Combine(spritesDir, "normal_kick_sheet.png"),
            16, 300, 420, normalKick);

        GenerateAliveIdleSheet(
            Path.Combine(spritesDir, "chibi_idle.png"),
            Path.Combine(spritesDir, "chibi_idle_sheet.png"),
            16, 260, 340);

        GenerateAliveIdleSheet(
            Path.Combine(spritesDir, "normal_idle.png"),
            Path.Combine(spritesDir, "normal_idle_sheet.png"),
            16, 300, 420);

        Console.WriteLine("All classical 8-keyframe -> 24-frame spline run sheets generated!");
        return 0;
    }

    private static RunKeyframe SampleRunCycle(double normalizedPhase)
    {
        // Periodic Catmull-Rom interpolation across the 8 canonical run keyframes!
        int n = RunKeys.Length;
        double pos = (normalizedPhase - Math.Floor(normalizedPhase)) * n;
        int i1 = ((int)Math.Floor(pos)) % n;
        double t = pos - Math.Floor(pos);

        int i0 = (i1 - 1 + n) % n;
        int i2 = (i1 + 1) % n;
        int i3 = (i1 + 2) % n;

        RunKeyframe k0 = RunKeys[i0];
        RunKeyframe k1 = RunKeys[i1];
        RunKeyframe k2 = RunKeys[i2];
        RunKeyframe k3 = RunKeys[i3];

        RunKeyframe r = new RunKeyframe();
        r.FrontThighDeg = CatmullRom(k0.FrontThighDeg, k1.FrontThighDeg, k2.FrontThighDeg, k3.FrontThighDeg, t);
        r.FrontKneeDeg = Math.Max(6.0, CatmullRom(k0.FrontKneeDeg, k1.FrontKneeDeg, k2.FrontKneeDeg, k3.FrontKneeDeg, t));
        r.BackThighDeg = CatmullRom(k0.BackThighDeg, k1.BackThighDeg, k2.BackThighDeg, k3.BackThighDeg, t);
        r.BackKneeDeg = Math.Max(6.0, CatmullRom(k0.BackKneeDeg, k1.BackKneeDeg, k2.BackKneeDeg, k3.BackKneeDeg, t));
        r.NearArmDeg = CatmullRom(k0.NearArmDeg, k1.NearArmDeg, k2.NearArmDeg, k3.NearArmDeg, t);
        r.FarArmDeg = CatmullRom(k0.FarArmDeg, k1.FarArmDeg, k2.FarArmDeg, k3.FarArmDeg, t);
        r.BodyDropRatio = CatmullRom(k0.BodyDropRatio, k1.BodyDropRatio, k2.BodyDropRatio, k3.BodyDropRatio, t);
        r.TorsoLeanDeg = CatmullRom(k0.TorsoLeanDeg, k1.TorsoLeanDeg, k2.TorsoLeanDeg, k3.TorsoLeanDeg, t);
        r.HeadCounterDeg = CatmullRom(k0.HeadCounterDeg, k1.HeadCounterDeg, k2.HeadCounterDeg, k3.HeadCounterDeg, t);
        r.SquashY = CatmullRom(k0.SquashY, k1.SquashY, k2.SquashY, k3.SquashY, t);
        return r;
    }

    private static double CatmullRom(double p0, double p1, double p2, double p3, double t)
    {
        double t2 = t * t;
        double t3 = t2 * t;
        return 0.5 * (
            (2.0 * p1) +
            (-p0 + p2) * t +
            (2.0 * p0 - 5.0 * p1 + 4.0 * p2 - p3) * t2 +
            (-p0 + 3.0 * p1 - 3.0 * p2 + p3) * t3
        );
    }

    private static void GenerateRunSheet(string sidePath, string outSheetPath, int frameCount, int cellW, int cellH, RunRig rig, string previewPath)
    {
        Console.WriteLine("Generating " + frameCount + "-frame spline run sheet: " + Path.GetFileName(outSheetPath));
        using (Bitmap srcRaw = new Bitmap(sidePath))
        using (Bitmap src = EnsureArgb(srcRaw))
        {
            int w = src.Width;
            int h = src.Height;

            float neckX = (float)(w * rig.NeckXRatio);
            float neckY = (float)(h * rig.NeckYRatio);
            float hipX = (float)(w * rig.HipXRatio);
            float hipY = (float)(h * rig.HipYRatio);
            float kneeY = (float)(h * rig.KneeYRatio);
            float shX = (float)(w * rig.ShoulderXRatio);
            float shY = (float)(h * rig.ShoulderYRatio);
            float elbowY = (float)(h * rig.ElbowYRatio);

            Bitmap headBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            Bitmap torsoBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            Bitmap thighBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            Bitmap shinBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            Bitmap upperArmBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            Bitmap forearmBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);

            SplitRunParts(src, rig, headBmp, torsoBmp, thighBmp, shinBmp, upperArmBmp, forearmBmp);

            Bitmap backThighBmp = ShadeBitmap(thighBmp, 0.76f, 0.74f, 0.85f);
            Bitmap backShinBmp = ShadeBitmap(shinBmp, 0.76f, 0.74f, 0.85f);
            Bitmap backUpperArmBmp = ShadeBitmap(upperArmBmp, 0.78f, 0.76f, 0.86f);
            Bitmap backForearmBmp = ShadeBitmap(forearmBmp, 0.78f, 0.76f, 0.86f);

            using (headBmp)
            using (torsoBmp)
            using (thighBmp)
            using (shinBmp)
            using (upperArmBmp)
            using (forearmBmp)
            using (backThighBmp)
            using (backShinBmp)
            using (backUpperArmBmp)
            using (backForearmBmp)
            using (Bitmap sheet = new Bitmap(cellW * frameCount, cellH, PixelFormat.Format32bppArgb))
            {
                using (Graphics sg = Graphics.FromImage(sheet)) sg.Clear(Color.Transparent);

                double scale = Math.Min((cellW * 0.68) / w, (cellH * 0.78) / h);

                // 8-frame contact sheet preview (every 3rd frame of 24 = all 8 canonical keyframes!)
                Bitmap preview = !string.IsNullOrEmpty(previewPath) ? new Bitmap(cellW * 8, cellH, PixelFormat.Format32bppArgb) : null;
                int previewSlot = 0;

                for (int i = 0; i < frameCount; i++)
                {
                    double phaseNorm = (double)i / frameCount;
                    double theta = Math.PI * 2.0 * phaseNorm;
                    RunKeyframe kf = SampleRunCycle(phaseNorm);

                    float fThigh = (float)(kf.FrontThighDeg * rig.StrideScale);
                    float fKnee = (float)(kf.FrontKneeDeg * rig.StrideScale);
                    float bThigh = (float)(kf.BackThighDeg * rig.StrideScale);
                    float bKnee = (float)(kf.BackKneeDeg * rig.StrideScale);

                    float dropPx = (float)(kf.BodyDropRatio * rig.DropScalePx * scale);
                    float squashY = (float)kf.SquashY;
                    float squashX = 2.0f - squashY;

                    using (Bitmap wavedTorso = ApplyGentleRunWind(torsoBmp, rig.HairStartXRatio, rig.WaveAmpPx, theta * 2.0, 5.5))
                    using (Bitmap wavedHead = ApplyGentleRunWind(headBmp, rig.HairStartXRatio + 0.08, rig.WaveAmpPx * 0.75, theta * 2.0 - 0.6, 4.0))
                    using (Bitmap frame = new Bitmap(cellW, cellH, PixelFormat.Format32bppArgb))
                    using (Graphics g = Graphics.FromImage(frame))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                        // Keep ground baseline consistent near bottom of cell
                        float cx = cellW * 0.47f;
                        float hipScreenY = cellH * 0.56f + dropPx;

                        Matrix baseMat = new Matrix();
                        baseMat.Translate(cx, hipScreenY);
                        baseMat.Scale((float)scale * squashX, (float)scale * squashY);
                        baseMat.Translate(-hipX, -hipY);

                        // Torso matrix has gentle athletic forward lean (-7 to -9 deg)
                        Matrix torsoMat = baseMat.Clone();
                        torsoMat.RotateAt((float)kf.TorsoLeanDeg, new PointF(hipX, hipY));

                        // Head matrix counter-rotates at the neck so eyes stay LEVEL looking straight ahead!
                        Matrix headMat = torsoMat.Clone();
                        headMat.RotateAt((float)kf.HeadCounterDeg, new PointF(neckX, neckY));

                        // 1. Far Arm (behind torso, bent at elbow, pumping forward/back!)
                        DrawBentArm(g, torsoMat, backUpperArmBmp, backForearmBmp, shX, shY, elbowY, (float)kf.FarArmDeg, (float)rig.ForearmBendDeg, -8.0f);

                        // 2. Far/Back Leg (behind body, depth-shaded)
                        DrawArticulatedLeg(g, baseMat, backThighBmp, backShinBmp, hipX, hipY, kneeY, bThigh, bKnee);

                        // 3. Near/Front Leg (in front of far leg, tucked cleanly under skirt)
                        DrawArticulatedLeg(g, baseMat, thighBmp, shinBmp, hipX, hipY, kneeY, fThigh, fKnee);

                        // 4. Torso + Skirt + Flowing Back Hair & Tail
                        GraphicsState stTorso = g.Save();
                        g.Transform = torsoMat;
                        g.DrawImage(wavedTorso, 0, 0, w, h);
                        g.Restore(stTorso);

                        // 5. Upright Level Head (looking forward with zero face-planting!)
                        GraphicsState stHead = g.Save();
                        g.Transform = headMat;
                        g.DrawImage(wavedHead, 0, 0, w, h);
                        g.Restore(stHead);

                        // 6. Near Arm (in front of torso, bent forward at elbow, pumping opposite to front leg!)
                        DrawBentArm(g, torsoMat, upperArmBmp, forearmBmp, shX, shY, elbowY, (float)kf.NearArmDeg, (float)rig.ForearmBendDeg, 0.0f);

                        using (Graphics sg = Graphics.FromImage(sheet))
                        {
                            sg.DrawImage(frame, i * cellW, 0, cellW, cellH);
                        }

                        if (preview != null && (i % 3 == 0) && previewSlot < 8)
                        {
                            using (Graphics pg = Graphics.FromImage(preview))
                            {
                                pg.DrawImage(frame, previewSlot * cellW, 0, cellW, cellH);
                            }
                            previewSlot++;
                        }
                    }
                }

                sheet.Save(outSheetPath, ImageFormat.Png);
                if (preview != null)
                {
                    string pdir = Path.GetDirectoryName(previewPath);
                    if (!Directory.Exists(pdir)) Directory.CreateDirectory(pdir);
                    preview.Save(previewPath, ImageFormat.Png);
                    preview.Dispose();
                }
            }
        }
    }

    private static void DrawArticulatedLeg(Graphics g, Matrix baseMat, Bitmap thighBmp, Bitmap shinBmp, float hipX, float hipY, float kneeY, float thighAngleDeg, float kneeBendDeg)
    {
        GraphicsState st = g.Save();

        // Facing LEFT: +angle swings thigh FORWARD (left), -angle swings thigh BACKWARD (right)
        Matrix thighMat = baseMat.Clone();
        thighMat.RotateAt(thighAngleDeg, new PointF(hipX, hipY));
        g.Transform = thighMat;
        g.DrawImage(thighBmp, 0, 0, thighBmp.Width, thighBmp.Height);

        // Knee always bends BACKWARD (-kneeBendDeg swings shin/heel backward/upward!)
        Matrix shinMat = thighMat.Clone();
        shinMat.RotateAt(-kneeBendDeg, new PointF(hipX, kneeY));
        g.Transform = shinMat;
        g.DrawImage(shinBmp, 0, 0, shinBmp.Width, shinBmp.Height);

        g.Restore(st);
    }

    private static void DrawBentArm(Graphics g, Matrix torsoMat, Bitmap upperArmBmp, Bitmap forearmBmp, float shX, float shY, float elbowY, float shoulderSwingDeg, float elbowBendForwardDeg, float offsetX)
    {
        GraphicsState st = g.Save();

        Matrix upperMat = torsoMat.Clone();
        if (Math.Abs(offsetX) > 0.1f)
        {
            upperMat.Translate(offsetX, -2.0f);
        }
        // Facing LEFT: +angle swings arm FORWARD (left), -angle swings arm BACKWARD (right)
        upperMat.RotateAt(shoulderSwingDeg, new PointF(shX, shY));
        g.Transform = upperMat;
        g.DrawImage(upperArmBmp, 0, 0, upperArmBmp.Width, upperArmBmp.Height);

        // Elbow always bends FORWARD (+angle bends forearm forward toward chest!)
        Matrix foreMat = upperMat.Clone();
        foreMat.RotateAt(elbowBendForwardDeg, new PointF(shX, elbowY));
        g.Transform = foreMat;
        g.DrawImage(forearmBmp, 0, 0, forearmBmp.Width, forearmBmp.Height);

        g.Restore(st);
    }

    private static void SplitRunParts(Bitmap src, RunRig rig, Bitmap headBmp, Bitmap torsoBmp, Bitmap thighBmp, Bitmap shinBmp, Bitmap upperArmBmp, Bitmap forearmBmp)
    {
        int w = src.Width;
        int h = src.Height;
        int neckY = (int)Math.Round(h * rig.NeckYRatio);
        int hipY = (int)Math.Round(h * rig.HipYRatio);
        int kneeY = (int)Math.Round(h * rig.KneeYRatio);
        int minLegX = (int)Math.Round(w * rig.LegMinXRatio);
        int maxLegX = (int)Math.Round(w * rig.LegMaxXRatio);
        int tailCutX = (int)Math.Round(w * rig.TailCutoffXRatio);

        int armMinX = (int)Math.Round(w * rig.ArmMinXRatio);
        int armMaxX = (int)Math.Round(w * rig.ArmMaxXRatio);
        int armMinY = (int)Math.Round(h * rig.ArmMinYRatio);
        int armMaxY = (int)Math.Round(h * rig.ArmMaxYRatio);
        int elbowY = (int)Math.Round(h * rig.ElbowYRatio);

        BitmapData sData = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        BitmapData hData = headBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        BitmapData bData = torsoBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        BitmapData tData = thighBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        BitmapData nData = shinBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        BitmapData uaData = upperArmBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        BitmapData faData = forearmBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);

        int stride = Math.Abs(sData.Stride);
        byte[] sPx = new byte[stride * h];
        byte[] hPx = new byte[stride * h];
        byte[] bPx = new byte[stride * h];
        byte[] tPx = new byte[stride * h];
        byte[] nPx = new byte[stride * h];
        byte[] uaPx = new byte[stride * h];
        byte[] faPx = new byte[stride * h];
        Marshal.Copy(sData.Scan0, sPx, 0, sPx.Length);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int off = y * stride + x * 4;
                byte a = sPx[off + 3];
                if (a == 0) continue;

                byte b = sPx[off], g = sPx[off + 1], r = sPx[off + 2];

                // 1. Split Head (above neckY, with 14px feathered overlap at neck/collar so counter-rotation stays seamless!)
                if (y <= neckY + 10)
                {
                    double headW = y <= neckY - 4 ? 1.0 : Math.Max(0.0, (neckY + 10 - y) / 14.0);
                    // Only front/top head & face counter-rotates cleanly; lower flowing back hair stays connected to torso
                    if (x <= w * 0.62 || y <= neckY - 2)
                    {
                        hPx[off] = b; hPx[off + 1] = g; hPx[off + 2] = r; hPx[off + 3] = ClampByte(a * headW);
                        if (headW >= 0.99) continue;
                    }
                }

                // 2. Extract bent-elbow arm layers (upper arm + forearm) with smooth feathering
                if (x >= armMinX && x <= armMaxX && y >= armMinY && y <= armMaxY)
                {
                    double nx = (x - (armMinX + armMaxX) * 0.5) / Math.Max(1.0, (armMaxX - armMinX) * 0.5);
                    double ny = (y - (armMinY + armMaxY) * 0.5) / Math.Max(1.0, (armMaxY - armMinY) * 0.5);
                    double r2 = nx * nx + ny * ny;
                    if (r2 <= 1.0)
                    {
                        double edgeFade = r2 <= 0.58 ? 1.0 : Math.Max(0.0, (1.0 - r2) / 0.42);
                        if (y <= elbowY + 8)
                        {
                            double uFade = y <= elbowY ? 1.0 : Math.Max(0.0, (elbowY + 8 - y) / 8.0);
                            uaPx[off] = b; uaPx[off + 1] = g; uaPx[off + 2] = r; uaPx[off + 3] = ClampByte(a * edgeFade * uFade);
                        }
                        if (y >= elbowY - 8)
                        {
                            double fFade = y >= elbowY ? 1.0 : Math.Max(0.0, (y - (elbowY - 8)) / 8.0);
                            faPx[off] = b; faPx[off + 1] = g; faPx[off + 2] = r; faPx[off + 3] = ClampByte(a * edgeFade * fFade);
                        }
                    }
                }

                // 3. Split articulated Leg (Thigh + Shin with feathered +/-14px knee overlap)
                bool inLegBand = y >= hipY - 6 && x >= minLegX && x <= maxLegX;
                bool isLegPixel = false;
                if (inLegBand)
                {
                    bool pastTailBoundary = x > tailCutX && y < (int)(h * 0.87);
                    bool looksLikeBlueTail = (b > r + 22 && b > g + 16 && y < (int)(h * 0.86));
                    if (!pastTailBoundary && !(x > (int)(w * 0.42) && looksLikeBlueTail))
                    {
                        isLegPixel = true;
                    }
                }

                if (isLegPixel && y >= hipY)
                {
                    if (y <= kneeY + 14)
                    {
                        double fade = y <= kneeY + 2 ? 1.0 : Math.Max(0.0, (kneeY + 14 - y) / 12.0);
                        tPx[off] = b; tPx[off + 1] = g; tPx[off + 2] = r; tPx[off + 3] = ClampByte(a * fade);
                    }
                    if (y >= kneeY - 14)
                    {
                        double fade = y >= kneeY - 2 ? 1.0 : Math.Max(0.0, (y - (kneeY - 14)) / 12.0);
                        nPx[off] = b; nPx[off + 1] = g; nPx[off + 2] = r; nPx[off + 3] = ClampByte(a * fade);
                    }
                    if (y < hipY + 10)
                    {
                        CopyPx(sPx, bPx, off);
                    }
                }
                else
                {
                    // Torso + skirt + back hair + tail
                    double torsoW = 1.0;
                    if (y <= neckY + 10 && (x <= w * 0.62 || y <= neckY - 2))
                    {
                        torsoW = y <= neckY - 4 ? 0.0 : Math.Min(1.0, (y - (neckY - 4)) / 14.0);
                    }
                    if (torsoW > 0.01)
                    {
                        bPx[off] = b; bPx[off + 1] = g; bPx[off + 2] = r; bPx[off + 3] = ClampByte(a * torsoW);
                    }
                }
            }
        }

        Marshal.Copy(hPx, 0, hData.Scan0, hPx.Length);
        Marshal.Copy(bPx, 0, bData.Scan0, bPx.Length);
        Marshal.Copy(tPx, 0, tData.Scan0, tPx.Length);
        Marshal.Copy(nPx, 0, nData.Scan0, nPx.Length);
        Marshal.Copy(uaPx, 0, uaData.Scan0, uaPx.Length);
        Marshal.Copy(faPx, 0, faData.Scan0, faPx.Length);
        src.UnlockBits(sData);
        headBmp.UnlockBits(hData);
        torsoBmp.UnlockBits(bData);
        thighBmp.UnlockBits(tData);
        shinBmp.UnlockBits(nData);
        upperArmBmp.UnlockBits(uaData);
        forearmBmp.UnlockBits(faData);
    }

    private static void GenerateKickSheet(string dragPath, string outSheetPath, int frameCount, int cellW, int cellH, KickRig rig)
    {
        using (Bitmap srcRaw = new Bitmap(dragPath))
        using (Bitmap src = EnsureArgb(srcRaw))
        {
            int w = src.Width;
            int h = src.Height;
            double scale = Math.Min((cellW * 0.80) / w, (cellH * 0.82) / h);

            using (Bitmap sheet = new Bitmap(cellW * frameCount, cellH, PixelFormat.Format32bppArgb))
            {
                using (Graphics sg = Graphics.FromImage(sheet)) sg.Clear(Color.Transparent);

                for (int i = 0; i < frameCount; i++)
                {
                    double theta = (Math.PI * 2.0 * i) / frameCount;
                    float sway = (float)(Math.Sin(theta) * 2.8);
                    float bobY = (float)(Math.Sin(theta * 2.0) * 2.5);

                    using (Bitmap deformed = ApplyDangleKickMesh(src, rig, theta))
                    using (Bitmap frame = new Bitmap(cellW, cellH, PixelFormat.Format32bppArgb))
                    using (Graphics g = Graphics.FromImage(frame))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                        g.TranslateTransform(cellW * 0.50f, cellH * 0.50f + bobY);
                        g.RotateTransform(sway);
                        g.ScaleTransform((float)scale, (float)scale);
                        g.TranslateTransform(-w * 0.5f, -h * 0.5f);
                        g.DrawImage(deformed, 0, 0, w, h);

                        using (Graphics sg = Graphics.FromImage(sheet))
                        {
                            sg.DrawImage(frame, i * cellW, 0, cellW, cellH);
                        }
                    }
                }
                sheet.Save(outSheetPath, ImageFormat.Png);
            }
        }
    }

    private static Bitmap ApplyDangleKickMesh(Bitmap src, KickRig rig, double phase)
    {
        int w = src.Width;
        int h = src.Height;
        Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);

        BitmapData sData = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        BitmapData dData = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        int stride = Math.Abs(sData.Stride);
        byte[] sPx = new byte[stride * h];
        byte[] dPx = new byte[stride * h];
        Marshal.Copy(sData.Scan0, sPx, 0, sPx.Length);

        double hipY = h * rig.HipYRatio;
        double legSpanY = Math.Max(1.0, h - hipY);
        double midX = w * rig.MidXRatio;
        double centerX = w * 0.5;

        for (int y = 0; y < h; y++)
        {
            double ny = (double)y / h;
            for (int x = 0; x < w; x++)
            {
                double sx = x;
                double sy = y;

                if (y > hipY)
                {
                    double ty = (y - hipY) / legSpanY;
                    double legWeight = ty * ty;
                    double sideBlend = Math.Max(-1.0, Math.Min(1.0, (x - midX) / (w * 0.06)));
                    double leftW = Math.Max(0.0, -sideBlend);
                    double rightW = Math.Max(0.0, sideBlend);

                    bool inLegBand = x >= w * (rig.LeftLegMinXRatio - 0.04) && x <= w * (rig.RightLegMaxXRatio + 0.04);
                    if (inLegBand)
                    {
                        double leftDx = Math.Sin(phase) * (w * 0.05) * legWeight;
                        double leftDy = Math.Max(0.0, Math.Sin(phase)) * (h * 0.04) * legWeight;
                        double rightDx = Math.Sin(phase + Math.PI) * (w * 0.05) * legWeight;
                        double rightDy = Math.Max(0.0, Math.Sin(phase + Math.PI)) * (h * 0.04) * legWeight;

                        sx -= (leftDx * leftW + rightDx * rightW);
                        sy += (leftDy * leftW + rightDy * rightW);
                    }
                }

                double distFromCenter = Math.Abs(x - centerX) / (w * 0.5);
                if (distFromCenter > 0.34 && ny > 0.24)
                {
                    double wOuter = (distFromCenter - 0.34) / 0.66;
                    wOuter = wOuter * wOuter;
                    double dir = x >= centerX ? 1.0 : -1.0;
                    sx -= Math.Sin(phase - ny * 4.5) * 5.5 * wOuter * dir;
                    sy -= Math.Cos(phase - ny * 3.2) * 5.0 * wOuter;
                }

                SampleBilinear(sPx, w, h, stride, sx, sy, dPx, y * stride + x * 4);
            }
        }

        Marshal.Copy(dPx, 0, dData.Scan0, dPx.Length);
        src.UnlockBits(sData);
        dst.UnlockBits(dData);
        return dst;
    }

    private static void GenerateAliveIdleSheet(string idlePath, string outSheetPath, int frameCount, int cellW, int cellH)
    {
        using (Bitmap srcRaw = new Bitmap(idlePath))
        using (Bitmap src = EnsureArgb(srcRaw))
        {
            int w = src.Width;
            int h = src.Height;
            double scale = Math.Min((cellW * 0.84) / w, (cellH * 0.86) / h);

            using (Bitmap sheet = new Bitmap(cellW * frameCount, cellH, PixelFormat.Format32bppArgb))
            {
                using (Graphics sg = Graphics.FromImage(sheet)) sg.Clear(Color.Transparent);

                for (int i = 0; i < frameCount; i++)
                {
                    double theta = (Math.PI * 2.0 * i) / frameCount;
                    using (Bitmap swayed = ApplyGentleFlutter(src, theta, 2.5))
                    using (Bitmap frame = new Bitmap(cellW, cellH, PixelFormat.Format32bppArgb))
                    using (Graphics g = Graphics.FromImage(frame))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.HighQuality;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                        float breathX = 1.0f + (float)(Math.Sin(theta) * 0.010);
                        float breathY = 1.0f - (float)(Math.Sin(theta) * 0.012);
                        float tilt = (float)(Math.Sin(theta) * 0.8);

                        g.TranslateTransform(cellW * 0.5f, cellH * 0.90f);
                        g.RotateTransform(tilt);
                        g.ScaleTransform((float)scale * breathX, (float)scale * breathY);
                        g.TranslateTransform(-w * 0.5f, -h * 0.94f);
                        g.DrawImage(swayed, 0, 0, w, h);

                        using (Graphics sg = Graphics.FromImage(sheet))
                        {
                            sg.DrawImage(frame, i * cellW, 0, cellW, cellH);
                        }
                    }
                }
                sheet.Save(outSheetPath, ImageFormat.Png);
            }
        }
    }

    private static Bitmap ApplyGentleRunWind(Bitmap src, double startXRatio, double ampPx, double phase, double windStretchPx)
    {
        int w = src.Width;
        int h = src.Height;
        Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);

        BitmapData sData = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        BitmapData dData = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        int stride = Math.Abs(sData.Stride);
        byte[] sPx = new byte[stride * h];
        byte[] dPx = new byte[stride * h];
        Marshal.Copy(sData.Scan0, sPx, 0, sPx.Length);

        double startX = w * startXRatio;
        double spanX = Math.Max(1.0, w - startX);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                double sx = x;
                double sy = y;

                if (x > startX && y > h * 0.14)
                {
                    double t = (x - startX) / spanX;
                    double weight = t * t;
                    double liftY = 3.5 * weight;
                    double waveY = Math.Sin(phase - t * 3.8 + (y / (double)h) * 2.2) * ampPx * weight;
                    double pullX = windStretchPx * weight * (0.75 + 0.25 * Math.Cos(phase - t * 2.4));
                    sy = y + liftY - waveY;
                    sx = x - pullX;
                }

                SampleBilinear(sPx, w, h, stride, sx, sy, dPx, y * stride + x * 4);
            }
        }

        Marshal.Copy(dPx, 0, dData.Scan0, dPx.Length);
        src.UnlockBits(sData);
        dst.UnlockBits(dData);
        return dst;
    }

    private static Bitmap ApplyGentleFlutter(Bitmap src, double phase, double ampPx)
    {
        int w = src.Width;
        int h = src.Height;
        Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);

        BitmapData sData = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        BitmapData dData = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        int stride = Math.Abs(sData.Stride);
        byte[] sPx = new byte[stride * h];
        byte[] dPx = new byte[stride * h];
        Marshal.Copy(sData.Scan0, sPx, 0, sPx.Length);

        double centerX = w * 0.5;
        for (int y = 0; y < h; y++)
        {
            double ny = (double)y / h;
            for (int x = 0; x < w; x++)
            {
                double distFromCenter = Math.Abs(x - centerX) / (w * 0.5);
                double sx = x;
                double sy = y;
                if (distFromCenter > 0.34 && ny > 0.24)
                {
                    double weight = (distFromCenter - 0.34) / 0.66;
                    weight = weight * weight;
                    sx = x - Math.Sin(phase - ny * 4.2) * ampPx * weight;
                    sy = y - Math.Cos(phase - ny * 3.0) * (ampPx * 0.55) * weight;
                }
                SampleBilinear(sPx, w, h, stride, sx, sy, dPx, y * stride + x * 4);
            }
        }

        Marshal.Copy(dPx, 0, dData.Scan0, dPx.Length);
        src.UnlockBits(sData);
        dst.UnlockBits(dData);
        return dst;
    }

    private static void SampleBilinear(byte[] src, int w, int h, int stride, double sx, double sy, byte[] dst, int dstOff)
    {
        int x0 = (int)Math.Floor(sx);
        int y0 = (int)Math.Floor(sy);
        int x1 = x0 + 1;
        int y1 = y0 + 1;

        if (x0 < 0 || y0 < 0 || x1 >= w || y1 >= h)
        {
            if (x0 >= 0 && y0 >= 0 && x0 < w && y0 < h)
            {
                CopyPx(src, dst, y0 * stride + x0 * 4, dstOff);
            }
            return;
        }

        double fx = sx - x0;
        double fy = sy - y0;
        double w00 = (1.0 - fx) * (1.0 - fy);
        double w10 = fx * (1.0 - fy);
        double w01 = (1.0 - fx) * fy;
        double w11 = fx * fy;

        int o00 = y0 * stride + x0 * 4;
        int o10 = y0 * stride + x1 * 4;
        int o01 = y1 * stride + x0 * 4;
        int o11 = y1 * stride + x1 * 4;

        double a = src[o00 + 3] * w00 + src[o10 + 3] * w10 + src[o01 + 3] * w01 + src[o11 + 3] * w11;
        if (a < 1.0) return;

        double b = (src[o00] * src[o00 + 3] * w00 + src[o10] * src[o10 + 3] * w10 + src[o01] * src[o01 + 3] * w01 + src[o11] * src[o11 + 3] * w11) / a;
        double g = (src[o00 + 1] * src[o00 + 3] * w00 + src[o10 + 1] * src[o10 + 3] * w10 + src[o01 + 1] * src[o01 + 3] * w01 + src[o11 + 1] * src[o11 + 3] * w11) / a;
        double r = (src[o00 + 2] * src[o00 + 3] * w00 + src[o10 + 2] * src[o10 + 3] * w10 + src[o01 + 2] * src[o01 + 3] * w01 + src[o11 + 2] * src[o11 + 3] * w11) / a;

        dst[dstOff] = ClampByte(b);
        dst[dstOff + 1] = ClampByte(g);
        dst[dstOff + 2] = ClampByte(r);
        dst[dstOff + 3] = ClampByte(a);
    }

    private static Bitmap ShadeBitmap(Bitmap src, float rf, float gf, float bf)
    {
        int w = src.Width;
        int h = src.Height;
        Bitmap dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        BitmapData sData = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        BitmapData dData = dst.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        int stride = Math.Abs(sData.Stride);
        byte[] px = new byte[stride * h];
        Marshal.Copy(sData.Scan0, px, 0, px.Length);

        for (int i = 0; i < px.Length; i += 4)
        {
            if (px[i + 3] == 0) continue;
            px[i] = ClampByte(px[i] * bf);
            px[i + 1] = ClampByte(px[i + 1] * gf);
            px[i + 2] = ClampByte(px[i + 2] * rf);
        }

        Marshal.Copy(px, 0, dData.Scan0, px.Length);
        src.UnlockBits(sData);
        dst.UnlockBits(dData);
        return dst;
    }

    private static Bitmap EnsureArgb(Bitmap src)
    {
        Bitmap bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp)) g.DrawImage(src, 0, 0, src.Width, src.Height);
        return bmp;
    }

    private static void CopyPx(byte[] src, byte[] dst, int off)
    {
        dst[off] = src[off];
        dst[off + 1] = src[off + 1];
        dst[off + 2] = src[off + 2];
        dst[off + 3] = src[off + 3];
    }

    private static void CopyPx(byte[] src, byte[] dst, int srcOff, int dstOff)
    {
        dst[dstOff] = src[srcOff];
        dst[dstOff + 1] = src[srcOff + 1];
        dst[dstOff + 2] = src[srcOff + 2];
        dst[dstOff + 3] = src[srcOff + 3];
    }

    private static byte ClampByte(double v)
    {
        if (v <= 0) return 0;
        if (v >= 255) return 255;
        return (byte)Math.Round(v);
    }
}
