using System;
using System.Collections.Generic;
using System.Linq;
using OpenCvSharp;

namespace FishTank
{
    public struct MarkerlessMetrics
    {
        public int ValidSides;
        // Accepted line inliers in clockwise screen order. Zero means the side failed.
        public int Top, Right, Bottom, Left;
        public int InlierCount;
        public int MinSideInliers;
        public double LineRmsPx;
        public double EdgeSupportFraction;
    }

    public sealed class MarkerlessScreenTracker : IDisposable
    {
        private const int DownscaleFactor = 4;
        private const double ReacquireAfterSeconds = 0.4;
        private const double MaxRmsPixels = 4.0;
        private const double MaxCornerErrorPixels = 10.0;
        private const double MaxLineRmsPixels = 3.5;
        private const double MaxEyeSpeedMmPerSecond = 1000.0;
        private const double EyeJumpAllowanceMm = 25.0;
        private const double MinComponentAreaFraction = 0.03;
        private const double MaxComponentAreaFraction = 0.92;
        private const int SamplesPerEdge = 48;
        private const int MinInliersPerSide = 6;
        private const double MinEdgeSpanFraction = 0.12;
        private const double RansacThresholdPx = 2.0;

        // HSV bounds for uniform green screen under camera exposure / white-balance variations.
        private static readonly Scalar GreenHsvLow = new Scalar(35, 55, 55);
        private static readonly Scalar GreenHsvHigh = new Scalar(88, 255, 255);

        private readonly Point3f[] screenCorners;
        private readonly double[,] intrinsics = new double[3, 3];
        private readonly double[] distortion;

        private readonly Mat objectMat, cameraMat, distortionMat;
        private readonly Mat smallRgba = new Mat();
        private readonly Mat smallBgr = new Mat();
        private readonly Mat smallHsv = new Mat();
        private readonly Mat greenMask = new Mat();
        private readonly Mat componentMask = new Mat();
        private readonly Mat labels = new Mat();
        private readonly Mat stats = new Mat();
        private readonly Mat centroids = new Mat();
        private readonly Mat morphOpenKernel;
        private readonly Mat morphCloseKernel;

        private readonly List<Point2f>[] sideSamples =
        {
            new List<Point2f>(SamplesPerEdge),
            new List<Point2f>(SamplesPerEdge),
            new List<Point2f>(SamplesPerEdge),
            new List<Point2f>(SamplesPerEdge)
        };
        private readonly List<Point2f>[] sideInliers =
        {
            new List<Point2f>(SamplesPerEdge),
            new List<Point2f>(SamplesPerEdge),
            new List<Point2f>(SamplesPerEdge),
            new List<Point2f>(SamplesPerEdge)
        };
        private readonly Point2f[] seedCorners = new Point2f[4];
        private readonly Point2f[] refinedCorners = new Point2f[4];
        private readonly double[] lineA = new double[4];
        private readonly double[] lineB = new double[4];
        private readonly double[] lineC = new double[4];

        private WindowPose previous;

        public string LastResult { get; private set; } = "NO_FRAME";

        public MarkerlessScreenTracker(CameraProfile camera, WindowProfile window)
        {
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 3; col++)
                    intrinsics[row, col] = camera.K[row][col];

            distortion = camera.Distortion;
            screenCorners = window.Corners.Clockwise.Select(point =>
                new Point3f((float)point[0], (float)point[1], (float)point[2])).ToArray();

            objectMat = Mat.FromArray(screenCorners);
            cameraMat = Mat.FromArray(intrinsics);
            distortionMat = Mat.FromArray(distortion);
            morphOpenKernel = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(3, 3));
            morphCloseKernel = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(5, 5));
        }

        public void Reset()
        {
            previous = null;
            LastResult = "NO_FRAME";
        }

        public WindowPose Track(Mat rgbaTopDown, double timestamp, out MarkerlessMetrics metrics)
        {
            metrics = default;
            if (rgbaTopDown == null || rgbaTopDown.Empty())
                return Reject("EMPTY_FRAME");

            if (previous != null && (timestamp < previous.Timestamp ||
                timestamp - previous.Timestamp >= ReacquireAfterSeconds))
            {
                Reset();
            }

            if (!TryExtractCoarseQuad(rgbaTopDown, out Point2f[] hullQuad))
                return Reject("NO_GREEN_REGION");

            SelectSeedCorners(hullQuad);

            int searchRadius = previous != null ? 28 : 36;
            if (!FitFourBoundaryLines(rgbaTopDown, searchRadius, out metrics))
                return Reject(metrics.ValidSides < 4 ? "INSUFFICIENT_EDGES" : "EXCESSIVE_LINE_RMS");

            if (!IntersectAdjacentLines(rgbaTopDown.Cols, rgbaTopDown.Rows, refinedCorners))
                return Reject("DEGENERATE_QUAD");

            WindowPose pose = SolvePose(refinedCorners, timestamp);
            if (pose == null)
                return Reject("NO_USABLE_POSE");
            if (pose.RmsPixels > MaxRmsPixels)
                return Reject("EXCESSIVE_RMS");
            if (pose.MaxErrorPixels > MaxCornerErrorPixels)
                return Reject("EXCESSIVE_CORNER_ERROR");
            if (previous != null && !WithinMotionLimit(previous, pose))
                return Reject("CONTINUITY_REJECTED");

            LastResult = "VALID";
            previous = pose;
            return pose;
        }

        private WindowPose Reject(string reason)
        {
            LastResult = reason;
            return null;
        }

        private bool TryExtractCoarseQuad(Mat rgbaTopDown, out Point2f[] quad)
        {
            quad = null;
            int fullW = rgbaTopDown.Cols;
            int fullH = rgbaTopDown.Rows;
            int smallW = Math.Max(64, fullW / DownscaleFactor);
            int smallH = Math.Max(64, fullH / DownscaleFactor);
            float sx = (float)fullW / smallW;
            float sy = (float)fullH / smallH;

            Cv2.Resize(rgbaTopDown, smallRgba, new Size(smallW, smallH), 0, 0, InterpolationFlags.Area);
            Cv2.CvtColor(smallRgba, smallBgr, ColorConversionCodes.RGBA2BGR);
            Cv2.CvtColor(smallBgr, smallHsv, ColorConversionCodes.BGR2HSV);
            Cv2.InRange(smallHsv, GreenHsvLow, GreenHsvHigh, greenMask);

            Cv2.MorphologyEx(greenMask, greenMask, MorphTypes.Open, morphOpenKernel);
            Cv2.MorphologyEx(greenMask, greenMask, MorphTypes.Close, morphCloseKernel);

            int numLabels = Cv2.ConnectedComponentsWithStats(greenMask, labels, stats, centroids);
            double smallArea = smallW * (double)smallH;
            double minArea = smallArea * MinComponentAreaFraction;
            double maxArea = smallArea * MaxComponentAreaFraction;

            int bestLabel = -1;
            int bestArea = 0;
            for (int lbl = 1; lbl < numLabels; lbl++)
            {
                int area = stats.At<int>(lbl, (int)ConnectedComponentsTypes.Area);
                if (area >= minArea && area <= maxArea && area > bestArea)
                {
                    bestArea = area;
                    bestLabel = lbl;
                }
            }

            if (bestLabel < 0)
                return false;

            Cv2.Compare(labels, new Scalar(bestLabel), componentMask, CmpTypes.EQ);

            Cv2.FindContours(componentMask, out Point[][] contours, out _, RetrievalModes.External, ContourApproximationModes.ApproxNone);
            if (contours == null || contours.Length == 0)
                return false;

            Point[] largest = contours[0];
            double largestArea = Cv2.ContourArea(largest);
            for (int i = 1; i < contours.Length; i++)
            {
                double a = Cv2.ContourArea(contours[i]);
                if (a > largestArea)
                {
                    largestArea = a;
                    largest = contours[i];
                }
            }

            if (largest.Length < 4)
                return false;

            Point[] hullInt = Cv2.ConvexHull(largest, clockwise: true);
            if (hullInt.Length < 4)
                return false;

            var hull = new Point2f[hullInt.Length];
            for (int i = 0; i < hullInt.Length; i++)
                hull[i] = new Point2f(hullInt[i].X * sx, hullInt[i].Y * sy);

            double perimeter = Cv2.ArcLength(hull, true);
            Point2f[] bestPoly = null;
            for (double eps = 0.015; eps <= 0.065; eps += 0.008)
            {
                Point2f[] approx = Cv2.ApproxPolyDP(hull, eps * perimeter, true);
                if (approx.Length == 4)
                {
                    bestPoly = approx;
                    break;
                }
                if (approx.Length > 4 && bestPoly == null)
                    bestPoly = approx;
            }

            if (bestPoly == null || bestPoly.Length < 4)
                return false;

            if (bestPoly.Length > 4)
            {
                bestPoly = ReducePolygonToFourCorners(bestPoly);
                if (bestPoly == null)
                    return false;
            }

            quad = OrderClockwise(bestPoly);
            return quad != null;
        }

        private static Point2f[] ReducePolygonToFourCorners(Point2f[] poly)
        {
            int n = poly.Length;
            var edges = new List<(int idx, double len)>(n);
            for (int i = 0; i < n; i++)
            {
                Point2f a = poly[i];
                Point2f b = poly[(i + 1) % n];
                double len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                edges.Add((i, len));
            }

            edges.Sort((a, b) => b.len.CompareTo(a.len));
            var top4 = edges.Take(4).Select(e => e.idx).OrderBy(idx => idx).ToArray();
            var result = new Point2f[4];
            for (int i = 0; i < 4; i++)
            {
                int i1 = top4[i];
                int i2 = top4[(i + 1) % 4];
                Point2f p1 = poly[i1];
                Point2f p2 = poly[(i1 + 1) % n];
                Point2f q1 = poly[i2];
                Point2f q2 = poly[(i2 + 1) % n];
                if (!IntersectTwoSegmentsAsLines(p1, p2, q1, q2, out result[i]))
                    return null;
            }
            return result;
        }

        private static bool IntersectTwoSegmentsAsLines(
            Point2f p1, Point2f p2, Point2f q1, Point2f q2, out Point2f intersection)
        {
            intersection = default;
            double a1 = p2.Y - p1.Y;
            double b1 = p1.X - p2.X;
            double c1 = a1 * p1.X + b1 * p1.Y;

            double a2 = q2.Y - q1.Y;
            double b2 = q1.X - q2.X;
            double c2 = a2 * q1.X + b2 * q1.Y;

            double det = a1 * b2 - a2 * b1;
            if (Math.Abs(det) < 1e-6)
                return false;

            double x = (b2 * c1 - b1 * c2) / det;
            double y = (a1 * c2 - a2 * c1) / det;
            if (!IsFinite(x) || !IsFinite(y))
                return false;

            intersection = new Point2f((float)x, (float)y);
            return true;
        }

        private Point2f[] OrderClockwise(Point2f[] pts)
        {
            float cx = 0f, cy = 0f;
            for (int i = 0; i < 4; i++)
            {
                cx += pts[i].X;
                cy += pts[i].Y;
            }
            cx *= 0.25f;
            cy *= 0.25f;

            // Sort by angle around centroid in image coordinates (Y down => clockwise).
            var sorted = pts.OrderBy(p => Math.Atan2(p.Y - cy, p.X - cx)).ToArray();

            int tlIdx = 0;
            if (previous != null)
            {
                double bestScore = double.MaxValue;
                for (int shift = 0; shift < 4; shift++)
                {
                    double score = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        Point2f a = sorted[(shift + k) % 4];
                        Point2f b = previous.ScreenPixels[k];
                        double dx = a.X - b.X;
                        double dy = a.Y - b.Y;
                        score += dx * dx + dy * dy;
                    }
                    if (score < bestScore)
                    {
                        bestScore = score;
                        tlIdx = shift;
                    }
                }
            }
            else
            {
                double minSum = double.MaxValue;
                for (int i = 0; i < 4; i++)
                {
                    double sum = sorted[i].X + sorted[i].Y;
                    if (sum < minSum)
                    {
                        minSum = sum;
                        tlIdx = i;
                    }
                }
            }

            var ordered = new Point2f[4];
            for (int i = 0; i < 4; i++)
                ordered[i] = sorted[(tlIdx + i) % 4];
            return ordered;
        }

        private void SelectSeedCorners(Point2f[] hullQuad)
        {
            if (previous == null)
            {
                Array.Copy(hullQuad, seedCorners, 4);
                return;
            }

            // If a hand occludes a corner, the convex hull pulls that corner inward
            // while the remaining corners stay near the previous frame's corners.
            // Prefer previous corners whenever any hull corner deviates strongly.
            int closeCount = 0;
            int farCount = 0;
            for (int i = 0; i < 4; i++)
            {
                float dx = hullQuad[i].X - previous.ScreenPixels[i].X;
                float dy = hullQuad[i].Y - previous.ScreenPixels[i].Y;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist <= 24.0)
                    closeCount++;
                else if (dist > 36.0)
                    farCount++;
            }

            if (farCount > 0 && closeCount >= 2)
                Array.Copy(previous.ScreenPixels, seedCorners, 4);
            else
                Array.Copy(hullQuad, seedCorners, 4);
        }

        private bool FitFourBoundaryLines(Mat rgba, int searchRadius, out MarkerlessMetrics metrics)
        {
            metrics = default;
            int w = rgba.Cols;
            int h = rgba.Rows;
            var indexer = rgba.GetGenericIndexer<Vec4b>();

            float cx = 0f, cy = 0f;
            for (int i = 0; i < 4; i++)
            {
                cx += seedCorners[i].X;
                cy += seedCorners[i].Y;
            }
            cx *= 0.25f;
            cy *= 0.25f;

            double sumSquaredErrors = 0;
            int totalInliers = 0;
            int minSideInliers = int.MaxValue;
            int validSides = 0;

            for (int side = 0; side < 4; side++)
            {
                List<Point2f> samples = sideSamples[side];
                List<Point2f> inliers = sideInliers[side];
                samples.Clear();
                inliers.Clear();

                Point2f p0 = seedCorners[side];
                Point2f p1 = seedCorners[(side + 1) % 4];
                double ex = p1.X - p0.X;
                double ey = p1.Y - p0.Y;
                double edgeLen = Math.Sqrt(ex * ex + ey * ey);
                if (edgeLen < 20.0)
                    continue;

                double tx = ex / edgeLen;
                double ty = ey / edgeLen;
                // Outward normal pointing away from the quad centroid.
                double nx = -ty;
                double ny = tx;
                double midX = 0.5 * (p0.X + p1.X);
                double midY = 0.5 * (p0.Y + p1.Y);
                if ((midX - cx) * nx + (midY - cy) * ny < 0)
                {
                    nx = -nx;
                    ny = -ny;
                }

                for (int k = 0; k < SamplesPerEdge; k++)
                {
                    double t = 0.04 + 0.92 * (k / (double)(SamplesPerEdge - 1));
                    double bx = p0.X + ex * t;
                    double by = p0.Y + ey * t;

                    if (TryLocateEdgeTransition(indexer, w, h, bx, by, nx, ny, searchRadius, out Point2f edgePt))
                        samples.Add(edgePt);
                }

                if (samples.Count < MinInliersPerSide)
                    continue;

                if (!FitLineRansacTls(samples, tx, ty, edgeLen, inliers,
                    out double a, out double b, out double c, out double sideSumSq))
                {
                    continue;
                }

                lineA[side] = a;
                lineB[side] = b;
                lineC[side] = c;
                switch (side)
                {
                    case 0: metrics.Top = inliers.Count; break;
                    case 1: metrics.Right = inliers.Count; break;
                    case 2: metrics.Bottom = inliers.Count; break;
                    case 3: metrics.Left = inliers.Count; break;
                }
                validSides++;
                totalInliers += inliers.Count;
                if (inliers.Count < minSideInliers)
                    minSideInliers = inliers.Count;
                sumSquaredErrors += sideSumSq;
            }

            double lineRms = totalInliers > 0 ? Math.Sqrt(sumSquaredErrors / totalInliers) : 999.0;
            metrics.ValidSides = validSides;
            metrics.InlierCount = totalInliers;
            metrics.MinSideInliers = validSides == 4 ? minSideInliers : 0;
            metrics.LineRmsPx = lineRms;
            metrics.EdgeSupportFraction = totalInliers / (4.0 * SamplesPerEdge);

            return validSides == 4 && lineRms <= MaxLineRmsPixels;
        }

        private static bool TryLocateEdgeTransition(
            Mat.Indexer<Vec4b> indexer, int w, int h,
            double bx, double by, double nx, double ny, int searchRadius,
            out Point2f edgePoint)
        {
            edgePoint = default;
            int count = searchRadius * 2 + 1;
            int bestIdx = -1;
            int bestDrop = 0;
            int prevScore = 0;

            // Sample along outward normal from interior (-searchRadius) to exterior (+searchRadius).
            // Keep track of green excess g - max(r, b) in a small stack-free pass.
            int innerGreenCount = 0;
            int innerGreenSum = 0;
            int outerNonGreenCount = 0;
            int outerGreenSum = 0;

            for (int idx = 0; idx < count; idx++)
            {
                int s = idx - searchRadius;
                int px = (int)Math.Round(bx + nx * s);
                int py = (int)Math.Round(by + ny * s);
                if ((uint)px >= (uint)w || (uint)py >= (uint)h)
                    return false;

                Vec4b rgba = indexer[py, px];
                int r = rgba.Item0;
                int g = rgba.Item1;
                int b = rgba.Item2;
                int gScore = g - (r > b ? r : b);

                if (s >= -searchRadius && s <= -4)
                {
                    innerGreenSum += gScore;
                    innerGreenCount++;
                }
                else if (s >= 4 && s <= searchRadius)
                {
                    // Reject warm skin pixels immediately outside the green edge so a hand
                    // resting across the screen edge does not create a false boundary sample.
                    bool warmSkin = r > g + 15 && (r > 100 || g > 100);
                    if (warmSkin)
                        return false;

                    outerGreenSum += gScore;
                    outerNonGreenCount++;
                }

                if (idx > 0)
                {
                    int drop = prevScore - gScore;
                    if (drop > bestDrop)
                    {
                        bestDrop = drop;
                        bestIdx = idx;
                    }
                }
                prevScore = gScore;
            }

            if (bestIdx <= 0 || innerGreenCount == 0 || outerNonGreenCount == 0)
                return false;

            double gInside = innerGreenSum / (double)innerGreenCount;
            double gOutside = outerGreenSum / (double)outerNonGreenCount;
            if (gInside < 35.0 || gOutside > 20.0 || bestDrop < 20)
                return false;

            // Subpixel midpoint interpolation around the steepest transition.
            double midThreshold = 0.5 * (gInside + gOutside);
            int s0 = (bestIdx - 1) - searchRadius;
            int s1 = bestIdx - searchRadius;
            int px0 = (int)Math.Round(bx + nx * s0);
            int py0 = (int)Math.Round(by + ny * s0);
            int px1 = (int)Math.Round(bx + nx * s1);
            int py1 = (int)Math.Round(by + ny * s1);
            Vec4b c0 = indexer[py0, px0];
            Vec4b c1 = indexer[py1, px1];
            double g0 = c0.Item1 - Math.Max(c0.Item0, c0.Item2);
            double g1 = c1.Item1 - Math.Max(c1.Item0, c1.Item2);
            double denom = g0 - g1;
            double frac = Math.Abs(denom) > 1e-3 ? Math.Max(0.0, Math.Min(1.0, (g0 - midThreshold) / denom)) : 0.5;
            double sStar = s0 + frac;

            edgePoint = new Point2f((float)(bx + nx * sStar), (float)(by + ny * sStar));
            return true;
        }

        private static bool FitLineRansacTls(
            List<Point2f> samples, double tx, double ty, double edgeLen,
            List<Point2f> inliersOut,
            out double a, out double b, out double c, out double sumSquared)
        {
            a = b = c = sumSquared = 0;
            int n = samples.Count;
            if (n < MinInliersPerSide)
                return false;

            int bestCount = -1;
            double bestScore = double.MaxValue;
            double bestA = 0, bestB = 0, bestC = 0;

            // Deterministic 2-point RANSAC over strided sample pairs.
            int step = n > 24 ? 2 : 1;
            for (int i = 0; i < n; i += step)
            {
                Point2f p = samples[i];
                for (int j = i + step; j < n; j += step)
                {
                    Point2f q = samples[j];
                    double dx = q.X - p.X;
                    double dy = q.Y - p.Y;
                    double len = Math.Sqrt(dx * dx + dy * dy);
                    if (len < 12.0)
                        continue;

                    double la = -dy / len;
                    double lb = dx / len;
                    double lc = -(la * p.X + lb * p.Y);

                    int count = 0;
                    double errSum = 0;
                    for (int k = 0; k < n; k++)
                    {
                        double d = Math.Abs(la * samples[k].X + lb * samples[k].Y + lc);
                        if (d <= RansacThresholdPx)
                        {
                            count++;
                            errSum += d * d;
                        }
                    }

                    if (count > bestCount || (count == bestCount && errSum < bestScore))
                    {
                        bestCount = count;
                        bestScore = errSum;
                        bestA = la;
                        bestB = lb;
                        bestC = lc;
                    }
                }
            }

            if (bestCount < MinInliersPerSide)
                return false;

            inliersOut.Clear();
            double minProj = double.MaxValue;
            double maxProj = double.MinValue;
            double meanX = 0, meanY = 0;
            for (int k = 0; k < n; k++)
            {
                Point2f pt = samples[k];
                double d = Math.Abs(bestA * pt.X + bestB * pt.Y + bestC);
                if (d <= RansacThresholdPx)
                {
                    inliersOut.Add(pt);
                    meanX += pt.X;
                    meanY += pt.Y;
                    double proj = pt.X * tx + pt.Y * ty;
                    if (proj < minProj) minProj = proj;
                    if (proj > maxProj) maxProj = proj;
                }
            }

            if (inliersOut.Count < MinInliersPerSide || (maxProj - minProj) < edgeLen * MinEdgeSpanFraction)
                return false;

            meanX /= inliersOut.Count;
            meanY /= inliersOut.Count;

            double sxx = 0, syy = 0, sxy = 0;
            for (int k = 0; k < inliersOut.Count; k++)
            {
                double dx = inliersOut[k].X - meanX;
                double dy = inliersOut[k].Y - meanY;
                sxx += dx * dx;
                syy += dy * dy;
                sxy += dx * dy;
            }

            // Principal direction angle theta = 0.5 * atan2(2 * sxy, sxx - syy).
            double theta = 0.5 * Math.Atan2(2.0 * sxy, sxx - syy);
            a = -Math.Sin(theta);
            b = Math.Cos(theta);
            c = -(a * meanX + b * meanY);

            sumSquared = 0;
            for (int k = 0; k < inliersOut.Count; k++)
            {
                double d = a * inliersOut[k].X + b * inliersOut[k].Y + c;
                sumSquared += d * d;
            }
            return true;
        }

        private bool IntersectAdjacentLines(int width, int height, Point2f[] cornersOut)
        {
            // Order: TL = Left (3) ∩ Top (0), TR = Top (0) ∩ Right (1), BR = Right (1) ∩ Bottom (2), BL = Bottom (2) ∩ Left (3).
            for (int i = 0; i < 4; i++)
            {
                int prev = (i + 3) % 4;
                double det = lineA[prev] * lineB[i] - lineA[i] * lineB[prev];
                if (Math.Abs(det) < 1e-6)
                    return false;

                double x = (lineB[prev] * lineC[i] - lineB[i] * lineC[prev]) / det;
                double y = (lineC[prev] * lineA[i] - lineC[i] * lineA[prev]) / det;
                if (!IsFinite(x) || !IsFinite(y) || x < -80 || x > width + 80 || y < -80 || y > height + 80)
                    return false;

                cornersOut[i] = new Point2f((float)x, (float)y);
            }

            // Ensure strictly convex clockwise polygon in image space (positive signed area in Y-down).
            double signedArea = 0;
            for (int i = 0; i < 4; i++)
            {
                Point2f p = cornersOut[i];
                Point2f q = cornersOut[(i + 1) % 4];
                signedArea += p.X * q.Y - q.X * p.Y;
            }
            return signedArea > 400.0;
        }

        private WindowPose SolvePose(Point2f[] imageCorners, double timestamp)
        {
            using (Mat imageMat = Mat.FromArray(imageCorners))
            {
                WindowPose tracked = previous == null ? null : Solve(
                    objectMat, imageMat, cameraMat, distortionMat, imageCorners, timestamp, previous);
                WindowPose fresh = Solve(
                    objectMat, imageMat, cameraMat, distortionMat, imageCorners, timestamp, null);

                if (Acceptable(tracked) != Acceptable(fresh))
                    return Acceptable(tracked) ? tracked : fresh;

                if (previous != null && Acceptable(tracked) && Acceptable(fresh) &&
                    WithinMotionLimit(previous, tracked) != WithinMotionLimit(previous, fresh))
                {
                    return WithinMotionLimit(previous, tracked) ? tracked : fresh;
                }

                return tracked != null && (fresh == null || tracked.RmsPixels <= fresh.RmsPixels + 0.3)
                    ? tracked
                    : fresh;
            }
        }

        private WindowPose Solve(Mat objectMat, Mat imageMat, Mat cameraMat, Mat distortionMat,
            Point2f[] imageCorners, double timestamp, WindowPose seed)
        {
            using (Mat rotation = seed == null ? new Mat() : Mat.FromArray(seed.Rotation))
            using (Mat translation = seed == null ? new Mat() : Mat.FromArray(seed.Translation))
            {
                try
                {
                    if (seed == null)
                    {
                        Cv2.SolvePnP(objectMat, imageMat, cameraMat, distortionMat, rotation, translation,
                            false, SolvePnPMethod.IPPE);
                        if (rotation.Empty() || translation.Empty())
                            return null;
                    }

                    Cv2.SolvePnP(objectMat, imageMat, cameraMat, distortionMat, rotation, translation,
                        true, SolvePnPMethod.Iterative);
                    if (rotation.Empty() || translation.Empty())
                        return null;

                    rotation.GetArray(out double[] r);
                    translation.GetArray(out double[] t);
                    if (r?.Length != 3 || t?.Length != 3 || !r.All(IsFinite) || !t.All(IsFinite))
                        return null;

                    Cv2.Rodrigues(r, out double[,] matrix, out _);
                    var eye = new Point3d(
                        -(matrix[0, 0] * t[0] + matrix[1, 0] * t[1] + matrix[2, 0] * t[2]),
                        -(matrix[0, 1] * t[0] + matrix[1, 1] * t[1] + matrix[2, 1] * t[2]),
                        -(matrix[0, 2] * t[0] + matrix[1, 2] * t[1] + matrix[2, 2] * t[2]));

                    if (eye.Z <= 0 || !IsFinite(eye.X) || !IsFinite(eye.Y) || !IsFinite(eye.Z) ||
                        !screenCorners.All(InFront))
                    {
                        return null;
                    }

                    Cv2.ProjectPoints(screenCorners, r, t, intrinsics, distortion, out Point2f[] fitted, out _);
                    double sumSq = 0;
                    double maxSq = 0;
                    for (int i = 0; i < fitted.Length; i++)
                    {
                        double dx = fitted[i].X - imageCorners[i].X;
                        double dy = fitted[i].Y - imageCorners[i].Y;
                        double sq = dx * dx + dy * dy;
                        sumSq += sq;
                        if (sq > maxSq) maxSq = sq;
                    }

                    double rms = Math.Sqrt(sumSq / fitted.Length);
                    double max = Math.Sqrt(maxSq);
                    if (!IsFinite(rms) || !fitted.All(p => IsFinite(p.X) && IsFinite(p.Y)))
                        return null;

                    return new WindowPose(eye, rms, max, fitted, r, t, matrix, timestamp, 0);

                    bool InFront(Point3f point) =>
                        matrix[2, 0] * point.X + matrix[2, 1] * point.Y + matrix[2, 2] * point.Z + t[2] > 0;
                }
                catch (OpenCVException)
                {
                    return null;
                }
            }
        }

        private static bool WithinMotionLimit(WindowPose a, WindowPose b)
        {
            double dx = a.EyeMm.X - b.EyeMm.X;
            double dy = a.EyeMm.Y - b.EyeMm.Y;
            double dz = a.EyeMm.Z - b.EyeMm.Z;
            double limit = EyeJumpAllowanceMm + MaxEyeSpeedMmPerSecond * (b.Timestamp - a.Timestamp);
            return dx * dx + dy * dy + dz * dz <= limit * limit;
        }

        private static bool Acceptable(WindowPose pose) =>
            pose != null && pose.RmsPixels <= MaxRmsPixels && pose.MaxErrorPixels <= MaxCornerErrorPixels;

        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        public void Dispose()
        {
            objectMat.Dispose();
            cameraMat.Dispose();
            distortionMat.Dispose();
            smallRgba.Dispose();
            smallBgr.Dispose();
            smallHsv.Dispose();
            greenMask.Dispose();
            componentMask.Dispose();
            labels.Dispose();
            stats.Dispose();
            centroids.Dispose();
            morphOpenKernel.Dispose();
            morphCloseKernel.Dispose();
        }
    }
}
