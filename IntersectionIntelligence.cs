using System;
using System.Globalization;
using ApexCommon;
using Rage;

namespace ApexTactics
{
    /// <summary>
    /// Optional LSPDFR pursuit-only AI police junction caution.
    /// 128 valid distinct junction-centre approximations derived from the supplied
    /// junctions.xml vJunctionMin/vJunctionMax boundaries (rounded XY).
    /// Does not alter signals, junctions.xml, civilian driving tasks or game archives.
    /// </summary>
    internal static class IntersectionIntelligence
    {
        private static readonly string SourceJunctionCenters = "174,-819;-261,-654;-799,-314;-1223,-1156;-1157,-1341;-1119,-927;-1080,-760;-1496,-258;-747,-837;256,-947;226,-1042;63,-1133;356,-665;-1652,-576;-450,-243;30,-773;-950,-1221;-188,-895;-280,-1429;-502,-838;398,-1046;-860,-654;-713,-26;-1467,-104;-1563,-180;-220,255;-1085,266;-856,214;-995,74;-700,-225;-631,-358;796,-1438;-1376,-806;-770,-112;-1562,-342;-2045,-400;200,196;106,-998;501,-156;399,-131;405,-857;-109,-701;772,-2065;-273,-1139;471,-314;530,-1688;-1574,-510;54,-1670;33,-284;-228,125;1724,3461;287,-854;181,-1596;-252,-50;216,-1134;-658,262;-78,-112;23,-771;-540,258;313,-385;-2174,-340;-880,-280;-1302,-348;-38,-945;-1449,275;218,-2390;-1036,-194;502,-1202;-283,-176;359,-1931;793,-1242;783,-1007;1210,-373;155,-1396;-983,-222;-1097,-1454;-127,-1739;358,-269;-713,-1594;-556,1;-1006,-350;-121,-712;-1286,-915;-1383,-392;-108,-229;-639,-835;184,-340;-411,-230;325,-1512;339,-1326;171,-1772;-568,-55;368,-1747;541,-1432;-25,-1608;465,-1635;275,-1860;455,-1418;-226,-1429;92,-1359;1140,-1729;-247,-1827;1241,-2056;-120,-1528;1404,-1761;-771,-1117;740,-2464;825,-1748;1137,380;-536,-964;1069,-1750;1338,-1614;-791,-66;152,-2036;-409,-1764;74,-162;-44,36;123,-25;381,-2180;219,-1927;1197,-760;2447,2501;-689,-71;-97,-1140;223,-2547;-1462,-440;-1612,-294;780,-688";
        private static readonly float[] Centers = ReadCenters();

        internal static bool IsNearKnownJunction(Vector3 position, float radius)
        {
            for (int i = 0; i < Centers.Length; i += 2)
            {
                float dx = Centers[i] - position.X, dy = Centers[i + 1] - position.Y;
                if (dx * dx + dy * dy <= radius * radius) return true;
            }
            return false;
        }

        private static float[] ReadCenters()
        {
            string[] pairs = SourceJunctionCenters.Split(';');
            float[] values = new float[pairs.Length * 2];
            for (int i = 0; i < pairs.Length; i++)
            {
                string[] xy = pairs[i].Split(',');
                values[i * 2] = float.Parse(xy[0], CultureInfo.InvariantCulture);
                values[i * 2 + 1] = float.Parse(xy[1], CultureInfo.InvariantCulture);
            }
            return values;
        }

        /// <summary>
        /// Modifies only the pursuit AI driver's requested target speed.
        /// At most a modest slowdown near known intersections; no stop tasks.
        /// Player and civilians are never modified.
        /// </summary>
        internal static float LimitPursuitSpeed(Vehicle policeCruiser, float requestedSpeed)
        {
            if (!Main.EnableIntersectionIntelligence ||
                !Main.EnableLawEnforcementVehicleRealism ||
                !Main.ApplyToAIVehicles ||
                StabilityGuard.IsUnderFramePressure ||
                !SafeExecution.IsValidEntity(policeCruiser) ||
                !LawVehicleRealism.IsEligible(policeCruiser))
                return requestedSpeed;

            float approach = Math.Max(15f, Math.Min(100f, Main.IntersectionApproachDistanceMeters));
            float minScale = Math.Max(0.65f, Math.Min(1f, Main.IntersectionMinSpeedMultiplier));
            float cx = policeCruiser.Position.X, cy = policeCruiser.Position.Y;
            float bestSq = approach * approach;
            bool found = false;
            for (int i = 0; i < Centers.Length; i += 2)
            {
                float dx = Centers[i] - cx, dy = Centers[i + 1] - cy;
                float distanceSq = dx * dx + dy * dy;
                if (distanceSq <= bestSq)
                {
                    bestSq = distanceSq;
                    found = true;
                }
            }
            if (!found) return requestedSpeed;

            // The source supplies junction centres, not lane-specific routes.
            // Small near-junction speed moderation only, not claims of traffic-light state.
            float dist = (float)Math.Sqrt(bestSq);
            float fraction = Math.Max(0f, Math.Min(1f, dist / approach));
            float multiplier = minScale + (1f - minScale) * fraction;
            return Math.Max(6f, requestedSpeed * multiplier);
        }
    }
}
