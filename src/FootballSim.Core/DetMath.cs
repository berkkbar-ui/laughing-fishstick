using System;

namespace FootballSim
{
    // Portable IEEE math for the 120 Hz simulation. MathF transcendentals call the
    // platform C runtime, so Windows UCRT and Linux glibc can differ by 1 ULP and
    // seeded matches drift. These routines use only +, -, *, / and Sqrt.
    public static class DetMath
    {
        public const float PI = 3.14159274f;
        const double Pi = 3.14159265358979323846;
        const double HalfPi = 1.57079632679489661923;
        const double TwoPi = 6.28318530717958647692;
        const double Ln2 = 0.69314718055994530942;
        const double InvLn2 = 1.44269504088896340736;

        public static float Abs(float x) => MathF.Abs(x);
        public static float Min(float a, float b) => MathF.Min(a, b);
        public static float Max(float a, float b) => MathF.Max(a, b);
        public static float Sqrt(float x) => MathF.Sqrt(x);
        public static int Sign(float x) => MathF.Sign(x);
        public static float Floor(float x) => MathF.Floor(x);
        public static float Ceiling(float x) => MathF.Ceiling(x);
        public static float Round(float x) => MathF.Round(x);

        public static float Sin(float x)
        {
            if (!float.IsFinite(x)) return float.NaN;
            SinCos(x, out float s, out _);
            return s;
        }

        public static float Cos(float x)
        {
            if (!float.IsFinite(x)) return float.NaN;
            SinCos(x, out _, out float c);
            return c;
        }

        public static float Tan(float x)
        {
            SinCos(x, out float s, out float c);
            return s / c;
        }

        public static float Atan(float x)
        {
            if (float.IsNaN(x)) return x;
            if (float.IsPositiveInfinity(x)) return PI * .5f;
            if (float.IsNegativeInfinity(x)) return -PI * .5f;
            return (float)AtanD(x);
        }

        public static float Atan2(float y, float x)
        {
            if (float.IsNaN(x) || float.IsNaN(y)) return float.NaN;
            bool yNeg = float.IsNegative(y), xNeg = float.IsNegative(x);
            if (float.IsPositiveInfinity(Abs(x)) || float.IsPositiveInfinity(Abs(y)))
            {
                if (float.IsPositiveInfinity(Abs(x)) && float.IsPositiveInfinity(Abs(y)))
                    return (float)((yNeg ? -1 : 1) * (xNeg ? 3 * Pi / 4 : Pi / 4));
                if (float.IsPositiveInfinity(Abs(y))) return yNeg ? -PI * .5f : PI * .5f;
                if (!xNeg) return yNeg ? -0f : 0f;
                return yNeg ? -PI : PI;
            }
            if (y == 0)
            {
                if (!xNeg) return y;
                return yNeg ? -PI : PI;
            }
            if (x == 0) return yNeg ? -PI * .5f : PI * .5f;
            double ax = Abs(x), ay = Abs(y);
            double a = ax >= ay ? AtanD(ay / ax) : HalfPi - AtanD(ax / ay);
            if (xNeg) a = Pi - a;
            return (float)(yNeg ? -a : a);
        }

        public static float Acos(float x)
        {
            if (float.IsNaN(x) || x < -1 || x > 1) return float.NaN;
            if (x == 1) return 0;
            if (x == -1) return PI;
            double xd = x;
            return (float)Atan2D(Math.Sqrt((1 - xd) * (1 + xd)), xd);
        }

        public static float Asin(float x)
        {
            if (float.IsNaN(x) || x < -1 || x > 1) return float.NaN;
            double xd = x;
            return (float)Atan2D(xd, Math.Sqrt((1 - xd) * (1 + xd)));
        }

        public static float Exp(float x)
        {
            if (float.IsNaN(x)) return x;
            if (x > 88.72283f) return float.PositiveInfinity;
            if (x < -103.97208f) return 0;
            double xd = x;
            int n = (int)Math.Round(xd * InvLn2);
            double r = xd - n * Ln2;
            double r2 = r * r;
            double p = 1 + r + r2 * (.5 + r * (1.0 / 6 + r * (1.0 / 24 + r * (1.0 / 120 + r * (1.0 / 720 + r * (1.0 / 5040 + r * (1.0 / 40320 + r * (1.0 / 362880 + r / 3628800))))))));
            return (float)Math.ScaleB(p, n);
        }

        public static float Log(float x)
        {
            if (float.IsNaN(x) || x < 0) return float.NaN;
            if (x == 0) return float.NegativeInfinity;
            if (float.IsPositiveInfinity(x)) return x;
            int bits = BitConverter.SingleToInt32Bits(x);
            int exp = ((bits >> 23) & 0xff) - 127;
            bits = (bits & 0x007fffff) | 0x3f800000;
            double m = BitConverter.Int32BitsToSingle(bits);
            if (m > 1.41421356237)
            {
                m *= .5;
                exp++;
            }
            double f = (m - 1) / (m + 1);
            double f2 = f * f;
            double p = f * (2 + f2 * (2.0 / 3 + f2 * (2.0 / 5 + f2 * (2.0 / 7 + f2 * (2.0 / 9 + f2 * (2.0 / 11 + f2 * (2.0 / 13 + f2 * (2.0 / 15))))))));
            return (float)(p + exp * Ln2);
        }

        static void SinCos(float x, out float sin, out float cos)
        {
            double xd = x;
            if (xd > 1e7 || xd < -1e7)
                xd -= TwoPi * Math.Truncate(xd / TwoPi);
            double k = xd * (2.0 / Pi);
            long n = (long)(k + (k >= 0 ? .5 : -.5));
            double y = ((xd - n * 1.57079632673412561417) - n * 6.077100506303966e-11) - n * 2.0222662487959506e-21;
            double s, c;
            switch ((int)(n & 3))
            {
                case 0: s = SinPoly(y); c = CosPoly(y); break;
                case 1: s = CosPoly(y); c = -SinPoly(y); break;
                case 2: s = -SinPoly(y); c = -CosPoly(y); break;
                default: s = -CosPoly(y); c = SinPoly(y); break;
            }
            sin = (float)s;
            cos = (float)c;
        }

        static double SinPoly(double x)
        {
            double z = x * x;
            return x + x * z * (-1.66666666666666324348e-01 + z * (8.33333333332248946124e-03 + z * (-1.98412698298579493134e-04 + z * (2.75573137070700676789e-06 + z * (-2.50507602534068634195e-08 + z * 1.58969099521155010221e-10)))));
        }

        static double CosPoly(double x)
        {
            double z = x * x;
            double r = z * (4.16666666666666019037e-02 + z * (-1.38888888888741095749e-03 + z * (2.48015872894767294178e-05 + z * (-2.75573143513906633035e-07 + z * (2.08757232129817482790e-09 + z * -1.13596475577881948265e-11)))));
            return 1.0 - .5 * z + r * z;
        }

        static readonly double[] AtanHi =
        [
            4.63647609000806093515e-01,
            7.85398163397448278999e-01,
            9.82793723247329054082e-01,
            1.57079632679489655800e+00
        ];
        static readonly double[] AtanLo =
        [
            2.26987774529616870924e-17,
            3.06161699786838301793e-17,
            1.39033110312309984516e-17,
            6.12323399573676603587e-17
        ];
        static readonly double[] AtanT =
        [
            3.33333333333329318027e-01,
            -1.99999999998764832476e-01,
            1.42857142725034663711e-01,
            -1.11111104054623557880e-01,
            9.09088713343650656196e-02,
            -7.69187620504482999495e-02,
            6.66107313738753120669e-02,
            -5.83357013379057348645e-02,
            4.97687799461593236017e-02,
            -3.65315727442169155270e-02,
            1.62858201153657823623e-02
        ];

        static double Atan2D(double y, double x)
        {
            if (x == 0) return y < 0 || (y == 0 && double.IsNegative(y)) ? -HalfPi : HalfPi;
            double ax = Math.Abs(x), ay = Math.Abs(y);
            double a = ax >= ay ? AtanD(ay / ax) : HalfPi - AtanD(ax / ay);
            if (x < 0) a = Pi - a;
            return y < 0 || (y == 0 && double.IsNegative(y)) ? -a : a;
        }

        static double AtanD(double x)
        {
            bool neg = x < 0;
            if (neg) x = -x;
            int id;
            if (x < .4375) id = -1;
            else if (x < .6875) { id = 0; x = (2 * x - 1) / (2 + x); }
            else if (x < 1.1875) { id = 1; x = (x - 1) / (x + 1); }
            else if (x < 2.4375) { id = 2; x = (x - 1.5) / (1 + 1.5 * x); }
            else { id = 3; x = -1 / x; }
            double z = x * x;
            double w = z * z;
            double s1 = z * (AtanT[0] + w * (AtanT[2] + w * (AtanT[4] + w * (AtanT[6] + w * (AtanT[8] + w * AtanT[10])))));
            double s2 = w * (AtanT[1] + w * (AtanT[3] + w * (AtanT[5] + w * (AtanT[7] + w * AtanT[9]))));
            double a = id < 0 ? x - x * (s1 + s2) : AtanHi[id] - ((x * (s1 + s2) - AtanLo[id]) - x);
            return neg ? -a : a;
        }
    }
}
