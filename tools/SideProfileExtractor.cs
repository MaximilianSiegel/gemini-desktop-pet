using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

/// <summary>
/// Extracts clean transparent left-side-profile full-body sprites from the user's
/// Gemini-chan character turnaround sheets (white background with crisp dark outlines).
/// </summary>
public class SideProfileExtractor
{
    public static int Main(string[] args)
    {
        if (args.Length < 4)
        {
            Console.WriteLine("Usage: SideProfileExtractor.exe <chibiSheet> <normalSheet> <outChibiSide> <outNormalSide>");
            return 1;
        }

        // Chibi sheet (1200x649): side profile is at roughly x=718..972, y=76..608
        ExtractRegion(args[0], args[2], new Rectangle(718, 76, 256, 532), 560, false);

        // Normal sheet (1200x787): side profile is at roughly x=460..700, y=0..492
        ExtractRegion(args[1], args[3], new Rectangle(460, 0, 240, 492), 560, true);

        Console.WriteLine("Extracted side profiles successfully.");
        return 0;
    }

    private static void ExtractRegion(string inputPath, string outputPath, Rectangle roi, int targetHeight, bool removeGuideLines)
    {
        using (Bitmap src = new Bitmap(inputPath))
        {
            Rectangle safeRoi = Rectangle.Intersect(roi, new Rectangle(0, 0, src.Width, src.Height));
            using (Bitmap crop = new Bitmap(safeRoi.Width, safeRoi.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(crop))
                {
                    g.DrawImage(src, new Rectangle(0, 0, safeRoi.Width, safeRoi.Height), safeRoi, GraphicsUnit.Pixel);
                }

                int w = crop.Width;
                int h = crop.Height;
                BitmapData data = crop.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                int stride = Math.Abs(data.Stride);
                byte[] px = new byte[stride * h];
                Marshal.Copy(data.Scan0, px, 0, px.Length);

                // If the sheet has faint horizontal dashed reference guide lines (normal turnaround sheet),
                // pre-clear very faint near-white neutral gray pixels near left/right margins before flood-fill.
                if (removeGuideLines)
                {
                    for (int y = 0; y < h; y++)
                    {
                        for (int x = 0; x < w; x++)
                        {
                            int off = y * stride + x * 4;
                            byte b = px[off], g = px[off + 1], r = px[off + 2];
                            int maxC = Math.Max(r, Math.Max(g, b));
                            int minC = Math.Min(r, Math.Min(g, b));
                            // Faint dashed guide lines are neutral light gray (sat < 14, lum > 175)
                            if ((maxC - minC) < 14 && minC > 175)
                            {
                                // Check if it's isolated horizontally/vertically (thin 1-2px dashed line)
                                bool aboveWhite = y > 1 && IsNearWhite(px, stride, x, y - 2);
                                bool belowWhite = y < h - 2 && IsNearWhite(px, stride, x, y + 2);
                                if (aboveWhite && belowWhite)
                                {
                                    px[off] = 255;
                                    px[off + 1] = 255;
                                    px[off + 2] = 255;
                                }
                            }
                        }
                    }
                }

                // Step 1: Border-connected flood fill of white/near-white background.
                // Stops cleanly at dark/colored anime outlines so white leg warmers & ruffles stay intact!
                bool[] isBg = new bool[w * h];
                Queue<int> q = new Queue<int>();

                Action<int, int> seed = delegate(int x, int y)
                {
                    int idx = y * w + x;
                    if (isBg[idx]) return;
                    if (IsBackgroundWhite(px, stride, x, y))
                    {
                        isBg[idx] = true;
                        q.Enqueue(idx);
                    }
                };

                for (int x = 0; x < w; x++) { seed(x, 0); seed(x, h - 1); }
                for (int y = 0; y < h; y++) { seed(0, y); seed(w - 1, y); }

                int[] dx = new int[] { 1, -1, 0, 0 };
                int[] dy = new int[] { 0, 0, 1, -1 };

                while (q.Count > 0)
                {
                    int cur = q.Dequeue();
                    int cx = cur % w;
                    int cy = cur / w;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = cx + dx[d];
                        int ny = cy + dy[d];
                        if (nx >= 0 && nx < w && ny >= 0 && ny < h)
                        {
                            int nidx = ny * w + nx;
                            if (!isBg[nidx] && IsBackgroundWhite(px, stride, nx, ny))
                            {
                                isBg[nidx] = true;
                                q.Enqueue(nidx);
                            }
                        }
                    }
                }

                // Step 2: Remove small disconnected stray fragments (e.g., stray sparkles/text/ticks from adjacent views)
                // by keeping only the largest connected foreground component (+ components very close to it).
                int[] comp = new int[w * h];
                List<int> compSizes = new List<int>();
                compSizes.Add(0);
                int maxCompId = 0;
                int maxCompSize = 0;

                for (int i = 0; i < w * h; i++)
                {
                    if (isBg[i] || comp[i] != 0) continue;
                    int cid = compSizes.Count;
                    int size = 0;
                    Queue<int> cq = new Queue<int>();
                    comp[i] = cid;
                    cq.Enqueue(i);
                    while (cq.Count > 0)
                    {
                        int cur = cq.Dequeue();
                        size++;
                        int cx = cur % w;
                        int cy = cur / w;
                        for (int oy = -1; oy <= 1; oy++)
                        {
                            int ny = cy + oy;
                            if (ny < 0 || ny >= h) continue;
                            for (int ox = -1; ox <= 1; ox++)
                            {
                                int nx = cx + ox;
                                if (nx < 0 || nx >= w) continue;
                                int nidx = ny * w + nx;
                                if (!isBg[nidx] && comp[nidx] == 0)
                                {
                                    comp[nidx] = cid;
                                    cq.Enqueue(nidx);
                                }
                            }
                        }
                    }
                    compSizes.Add(size);
                    if (size > maxCompSize)
                    {
                        maxCompSize = size;
                        maxCompId = cid;
                    }
                }

                // Discard tiny stray components (like dashed guide dots or stray sparkles outside the character)
                for (int i = 0; i < w * h; i++)
                {
                    if (!isBg[i] && comp[i] != maxCompId)
                    {
                        isBg[i] = true;
                    }
                }

                // Step 3: Clear background and apply smooth 1px anti-aliased edge feathering on white border pixels
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int idx = y * w + x;
                        int off = y * stride + x * 4;
                        if (isBg[idx])
                        {
                            px[off] = 0; px[off + 1] = 0; px[off + 2] = 0; px[off + 3] = 0;
                            continue;
                        }

                        bool touchesBg = false;
                        for (int d = 0; d < 4; d++)
                        {
                            int nx = x + dx[d];
                            int ny = y + dy[d];
                            if (nx >= 0 && nx < w && ny >= 0 && ny < h && isBg[ny * w + nx])
                            {
                                touchesBg = true;
                                break;
                            }
                        }

                        if (touchesBg)
                        {
                            byte b = px[off], g = px[off + 1], r = px[off + 2];
                            int lum = (r * 30 + g * 59 + b * 11) / 100;
                            if (lum > 228)
                            {
                                double a = Math.Max(0.15, (255.0 - lum) / 27.0);
                                px[off + 3] = (byte)Math.Round(255.0 * a);
                            }
                        }
                    }
                }

                // Compute tight bounding box
                int minX = w, minY = h, maxX = -1, maxY = -1;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        if (px[y * stride + x * 4 + 3] > 20)
                        {
                            if (x < minX) minX = x;
                            if (y < minY) minY = y;
                            if (x > maxX) maxX = x;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                Marshal.Copy(px, 0, data.Scan0, px.Length);
                crop.UnlockBits(data);

                int cw = maxX - minX + 1;
                int ch = maxY - minY + 1;
                int pad = Math.Max(6, (int)(Math.Max(cw, ch) * 0.03));
                int pw = cw + pad * 2;
                int ph = ch + pad * 2;
                double scale = (double)targetHeight / ph;
                int outW = Math.Max(1, (int)Math.Round(pw * scale));
                int outH = Math.Max(1, (int)Math.Round(ph * scale));
                int dstPad = (int)Math.Round(pad * scale);

                string outDir = Path.GetDirectoryName(outputPath);
                if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);

                using (Bitmap finalBmp = new Bitmap(outW, outH, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(finalBmp))
                {
                    g.Clear(Color.Transparent);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(crop, new Rectangle(dstPad, dstPad, outW - dstPad * 2, outH - dstPad * 2), new Rectangle(minX, minY, cw, ch), GraphicsUnit.Pixel);
                    finalBmp.Save(outputPath, ImageFormat.Png);
                }
            }
        }
    }

    private static bool IsNearWhite(byte[] px, int stride, int x, int y)
    {
        int off = y * stride + x * 4;
        return px[off] > 235 && px[off + 1] > 235 && px[off + 2] > 235;
    }

    private static bool IsBackgroundWhite(byte[] px, int stride, int x, int y)
    {
        int off = y * stride + x * 4;
        byte b = px[off], g = px[off + 1], r = px[off + 2];
        int minC = Math.Min(r, Math.Min(g, b));
        int maxC = Math.Max(r, Math.Max(g, b));
        // Pure/near-white background; stops cleanly at purple/navy/lavender outlines
        return minC >= 232 && (maxC - minC) <= 18;
    }
}
