using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

/// <summary>
/// Converts chroma-key green (#00FF00) raw sprites into crisp, edge-defringed,
/// tightly cropped transparent PNG assets for the Gemini Desktop Pet.
/// Compiles directly with .NET Framework 4.8 csc.exe.
/// </summary>
public class SpriteProcessor
{
    public static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("Usage: SpriteProcessor.exe <inputDir> <outputDir> [maxHeight]");
            return 1;
        }

        string inputDir = args[0];
        string outputDir = args[1];
        int defaultMaxHeight = args.Length >= 3 ? int.Parse(args[2]) : 512;

        if (!Directory.Exists(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        List<string> files = new List<string>();
        files.AddRange(Directory.GetFiles(inputDir, "*.png"));
        files.AddRange(Directory.GetFiles(inputDir, "*.jpg"));
        files.AddRange(Directory.GetFiles(inputDir, "*.jpeg"));
        files.Sort(StringComparer.OrdinalIgnoreCase);

        foreach (string file in files)
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            bool isLogo = stem.Equals("logo_raw", StringComparison.OrdinalIgnoreCase);
            string outName = isLogo ? "logo.png" : (stem + ".png");
            string outPath = Path.Combine(outputDir, outName);
            int targetHeight = isLogo ? 256 : defaultMaxHeight;

            Console.WriteLine("Processing " + Path.GetFileName(file) + " -> " + outName + " ...");
            ProcessSingleImage(file, outPath, targetHeight, isLogo);
        }

        Console.WriteLine("All sprites processed successfully.");
        return 0;
    }

    private static void ProcessSingleImage(string inputPath, string outputPath, int targetHeight, bool squarePad)
    {
        using (Bitmap src = new Bitmap(inputPath))
        using (Bitmap argb = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(argb))
            {
                g.DrawImage(src, 0, 0, src.Width, src.Height);
            }

            int w = argb.Width;
            int h = argb.Height;
            BitmapData data = argb.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            byte[] pixels = new byte[Math.Abs(data.Stride) * h];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            int stride = Math.Abs(data.Stride);

            // Step 1: Flood-fill from all 4 image borders to mark definitely-background green pixels.
            bool[] isBg = new bool[w * h];
            Queue<int> queue = new Queue<int>();

            Action<int, int> tryEnqueue = delegate(int x, int y)
            {
                int idx = y * w + x;
                if (isBg[idx]) return;
                int offset = y * stride + x * 4;
                byte b = pixels[offset];
                byte g = pixels[offset + 1];
                byte r = pixels[offset + 2];
                if (IsChromaGreen(r, g, b))
                {
                    isBg[idx] = true;
                    queue.Enqueue(idx);
                }
            };

            for (int x = 0; x < w; x++)
            {
                tryEnqueue(x, 0);
                tryEnqueue(x, h - 1);
            }
            for (int y = 0; y < h; y++)
            {
                tryEnqueue(0, y);
                tryEnqueue(w - 1, y);
            }

            int[] dx = new int[] { 1, -1, 0, 0 };
            int[] dy = new int[] { 0, 0, 1, -1 };

            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                int cx = cur % w;
                int cy = cur / w;

                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + dx[d];
                    int ny = cy + dy[d];
                    if (nx >= 0 && nx < w && ny >= 0 && ny < h)
                    {
                        int nidx = ny * w + nx;
                        if (!isBg[nidx])
                        {
                            int off = ny * stride + nx * 4;
                            if (IsChromaGreen(pixels[off + 2], pixels[off + 1], pixels[off]))
                            {
                                isBg[nidx] = true;
                                queue.Enqueue(nidx);
                            }
                        }
                    }
                }
            }

            // Step 2: Also remove enclosed chroma-green holes (e.g., gaps between hair strands, arms, and legs)
            // using a slightly stricter green check so no character colors are ever touched.
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    if (isBg[idx]) continue;
                    int off = y * stride + x * 4;
                    if (IsStrongChromaGreen(pixels[off + 2], pixels[off + 1], pixels[off]))
                    {
                        isBg[idx] = true;
                    }
                }
            }

            // Step 3: Compute soft alpha & green spill suppression along borders (2px halo).
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    int off = y * stride + x * 4;
                    if (isBg[idx])
                    {
                        pixels[off] = 0;
                        pixels[off + 1] = 0;
                        pixels[off + 2] = 0;
                        pixels[off + 3] = 0;
                        continue;
                    }

                    byte b = pixels[off];
                    byte g = pixels[off + 1];
                    byte r = pixels[off + 2];

                    // Check if adjacent to a background pixel (within 2px)
                    bool nearBg = false;
                    int bgNeighbors = 0;
                    for (int oy = -2; oy <= 2; oy++)
                    {
                        int ny = y + oy;
                        if (ny < 0 || ny >= h) continue;
                        for (int ox = -2; ox <= 2; ox++)
                        {
                            int nx = x + ox;
                            if (nx < 0 || nx >= w) continue;
                            if (isBg[ny * w + nx])
                            {
                                nearBg = true;
                                if (Math.Abs(ox) <= 1 && Math.Abs(oy) <= 1) bgNeighbors++;
                            }
                        }
                    }

                    if (nearBg)
                    {
                        int maxRB = Math.Max(r, b);
                        int excessG = g - maxRB;

                        if (excessG > 12)
                        {
                            // Feather alpha proportionally to green excess on anti-aliased edge
                            double greenRatio = Math.Min(1.0, (excessG - 12) / 95.0);
                            double alphaFactor = Math.Max(0.0, 1.0 - greenRatio);
                            if (bgNeighbors >= 5 && excessG > 35)
                            {
                                alphaFactor *= 0.35;
                            }
                            pixels[off + 3] = (byte)Math.Round(255.0 * alphaFactor);

                            // Despill: clamp green channel down to max(r, b) so there's zero green fringe
                            pixels[off + 1] = (byte)Math.Min((int)g, maxRB);
                        }
                    }
                }
            }

            // Step 4: Remove isolated 1-pixel stray speckles and compute tight bounding box
            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int off = y * stride + x * 4;
                    if (pixels[off + 3] > 24)
                    {
                        if (x < minX) minX = x;
                        if (y < minY) minY = y;
                        if (x > maxX) maxX = x;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            argb.UnlockBits(data);

            if (maxX <= minX || maxY <= minY)
            {
                argb.Save(outputPath, ImageFormat.Png);
                return;
            }

            int cropW = maxX - minX + 1;
            int cropH = maxY - minY + 1;
            int pad = Math.Max(6, (int)(Math.Max(cropW, cropH) * (squarePad ? 0.10 : 0.02)));

            if (squarePad)
            {
                int side = targetHeight;
                int inner = (int)(side * 0.84);
                double scale = Math.Min((double)inner / cropW, (double)inner / cropH);
                int drawW = Math.Max(1, (int)Math.Round(cropW * scale));
                int drawH = Math.Max(1, (int)Math.Round(cropH * scale));
                int dstX = (side - drawW) / 2;
                int dstY = (side - drawH) / 2;

                using (Bitmap finalBmp = new Bitmap(side, side, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(finalBmp))
                {
                    g.Clear(Color.Transparent);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(argb, new Rectangle(dstX, dstY, drawW, drawH), new Rectangle(minX, minY, cropW, cropH), GraphicsUnit.Pixel);
                    finalBmp.Save(outputPath, ImageFormat.Png);
                }
            }
            else
            {
                int paddedW = cropW + pad * 2;
                int paddedH = cropH + pad * 2;
                double scale = paddedH > targetHeight ? (double)targetHeight / paddedH : 1.0;
                int outW = Math.Max(1, (int)Math.Round(paddedW * scale));
                int outH = Math.Max(1, (int)Math.Round(paddedH * scale));
                int dstPad = (int)Math.Round(pad * scale);

                using (Bitmap finalBmp = new Bitmap(outW, outH, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(finalBmp))
                {
                    g.Clear(Color.Transparent);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(argb, new Rectangle(dstPad, dstPad, outW - dstPad * 2, outH - dstPad * 2), new Rectangle(minX, minY, cropW, cropH), GraphicsUnit.Pixel);
                    finalBmp.Save(outputPath, ImageFormat.Png);
                }
            }
        }
    }

    private static bool IsChromaGreen(byte r, byte g, byte b)
    {
        // Matches bright chroma green background & soft green shadows around edges
        int maxRB = Math.Max(r, b);
        if (g < 80) return false;
        int diff = g - maxRB;
        if (diff >= 42 && g >= 110) return true;
        if (diff >= 28 && g >= 160 && b < 130 && r < 130) return true;
        return false;
    }

    private static bool IsStrongChromaGreen(byte r, byte g, byte b)
    {
        // Stricter threshold for enclosed holes between hair strands & legs
        int maxRB = Math.Max(r, b);
        return g >= 140 && (g - maxRB) >= 60 && r < 140 && b < 140;
    }
}
