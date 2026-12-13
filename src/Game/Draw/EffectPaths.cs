#nullable disable warnings
using Aow.Game.Combat;

using Aow.Game.World.Map;

using Aow.Game.World.Terrain;

using Aow.Rtl;

using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Draw;

internal static class EffectPaths
{

    internal static void MakeLinePath(int x1, int y1, int x2, int y2, int steps, Point3DList list)
    {
        if (steps < 2)
        {
            steps = 2;
        }

        for (int i = 0; i <= steps - 1; i++)
        {
            Point3D xYZ = new();
            list.Add(xYZ);
            xYZ.X = x1 + ((x2 - x1) * i / (steps - 1));
            xYZ.Y = y1 + ((y2 - y1) * i / (steps - 1));
        }
    }

    internal static void MakeSwarmPath(int step, int radius, int phase, int angle, int x, int y, SwarmDirection direction, Point3DList list)
    {
        int total = 0;
        do
        {
            float radians = (float)((double)(angle * Math.PI) / 180);
            int b = (phase + angle) % 180;
            float r = b switch
            {
                >= 0 and <= 89 => (float)((double)((double)((double)b / 90 * ((double)b / 90)) * radius) + radius),
                _ => (float)((double)((double)((double)(180 - b) / 90 * ((double)(180 - b) / 90)) * radius) + radius),
            };
            Point3D xYZ = new()
            {
                X = Round((double)Math.Sin(radians) * r) + x,
                Y = Round((double)Math.Cos(radians) * r) + y
            };
            list.Add(xYZ);
            switch (direction)
            {
                case SwarmDirection.Forward:
                    angle += step;
                    if (angle >= 360)
                    {
                        angle -= 360;
                    }

                    break;
                case SwarmDirection.Backward:
                    angle -= step;
                    // { sic: tests 360 instead of 0, so the angle is never wrapped back }
                    if (angle < 360)
                    {
                        angle += 360;
                    }

                    break;
                default:
                    break;
            }

            total += step;
        }
        while (!(total >= 360));
    }

    internal static void MakeLightningPath(int x1, int y1, int x2, int y2, Point3DList list)
    {
        int cx = x1;
        int cy = y1;
        float angle = GetAngle(x1, y1, x2, y2);
        float a2 = angle;
        int length = Round(Math.Sqrt(((x2 - x1) * (x2 - x1)) + ((y2 - y1) * (y2 - y1))));
        int dist = 0;
        int seg = DelphiRandom.Random(15) + 5;
        while (dist + seg < length)
        {
            // The jitter changes the projected segment, the loop count and the later draw count.
            a2 = (double)a2 > angle ? (float)((double)angle - double.DegreesToRadians(DelphiRandom.Random(40) + 40)) : (float)((double)angle + double.DegreesToRadians(DelphiRandom.Random(40) + 40));

            double cos = Math.Cos(angle);
            double mathCos = Math.Cos(a2);
            int hexX = x1 - Round((double)cos * dist) - Round((double)mathCos * seg);
            double sin = Math.Sin(angle);
            double mathSin = Math.Sin(a2);
            int hexY = y1 - Round((double)sin * dist) - Round((double)mathSin * seg);
            MakeLinePath(cx, cy, hexX, hexY, steps: seg, list);
            cx = hexX;
            cy = hexY;
            seg = Math.Abs(Round((double)Math.Cos((double)a2 - angle) * seg));
            dist += seg;
            seg = DelphiRandom.Random(15) + 5;
        }

        MakeLinePath(cx, cy, x2, y2, steps: length - dist, list);
        int count = list.Count;
        list[count - 1].Z = 1;
    }

    internal static void MakeArcPath(int x, int y, int angle, ref float z, in float speed, ref float vz, in float gravity, Point3DList list)
    {
        float arcX = x;
        float arcY = y;
        float deltaX = (float)((double)Math.Cos(angle) * speed);
        float deltaY = (float)((double)Math.Sin(angle) * speed);
        if ((double)gravity > 0)
        {
            while ((double)z >= 0)
            {
                Point3D xYZ = new()
                {
                    X = Round(arcX),
                    Y = Round(arcY),
                    Z = Round(z)
                };
                list.Add(xYZ);
                arcX = (float)((double)arcX + deltaX);
                arcY = (float)((double)arcY + deltaY);
                vz = (float)((double)vz - gravity);
                z = (float)((double)z + vz);
            }
        }
    }

    internal static void MakeArcPathXY(int x1, int y1, int x2, int y2, int stepSize, int height, Point3DList list)
    {
        int i = 0;
        int deltaX = Math.Abs(x2 - x1);
        int deltaY = Math.Abs(y2 - y1);
        int steps = (deltaX + deltaY) / stepSize;
        if (steps < 2)
        {
            steps = 2;
        }

        while (i <= steps)
        {
            Point3D xYZ = new();
            list.Add(xYZ);
            xYZ.X = x1 + ((x2 - x1) * i / steps);
            xYZ.Y = y1 + ((y2 - y1) * i / steps);
            double pi = Math.PI;
            xYZ.Z = Round((double)Math.Sin((double)(i * pi) / steps) * height);
            i += 1;
        }
    }

    internal static float GetAngle(int x1, int y1, int x2, int y2)
    {
        float result = x1 == x2 ? (float)(Math.PI / 2) : (float)Math.Atan((double)(y2 - y1) / (x2 - x1));
        if (x2 > x1)
        {
            return (float)((double)result + Math.PI);
        }
        else
        {
            if (y1 < y2 && x2 == x1)
            {
                return (float)((double)result + Math.PI);
            }
        }

        return result;
    }

    internal static void CreateFire(int chance, int hexX, int hexY, GameEngine? engine)
    {
        if (CombatMap.Current.MapContainer.GetMapLevel(0).GetField(hexX, hexY).TerrainNumber != TerrainType.Border.ToOriginal())
        {
            if (CombatMap.Current.MapContainer.GetMapLevel(0).GetField(hexX, hexY).FindOwnedChild(CombatFire.ClassId) is null)
            {
                if (StrategicMap.Current.Random(100) < chance)
                {
                    bool canBurn = false;
                    if (CombatMap.Current.MapContainer.GetMapLevel(0).GetField(hexX, hexY).GetDecorationType() is 9 or 1 or 2 or 3)
                    {
                        canBurn = true;
                    }
                    else
                    {
                        CombatImageLibraryTerrain terrain = CombatMap.Current.MapContainer.GetMapLevel(0).GetField(hexX, hexY).FindOwnedChild<CombatImageLibraryTerrain>(CombatImageLibraryTerrain.ClassId);
                        if (terrain is not null)
                        {
                            if (terrain.BurnValue > 0)
                            {
                                canBurn = true;
                            }
                        }

                        CityWall wall = CombatMap.Current.MapContainer.GetMapLevel(0).GetField(hexX, hexY).FindOwnedChild<CityWall>(CityWall.ClassId);
                        if (wall is not null)
                        {
                            if (wall.WallType == 1)
                            {
                                if (wall.HitPoints > 0)
                                {
                                    canBurn = true;
                                }
                            }
                        }
                    }

                    if (canBurn)
                    {
                        CombatFire fire = new(null) { Holder = engine };
                        if (!CombatMap.Current.PlaceHex(fire, hexX, hexY, L: 0))
                        {
                            fire?.Dispose();
                        }
                    }
                }
            }
        }
    }
}
