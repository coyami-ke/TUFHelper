using System;
using System.Collections.Generic;
using System.Linq;

namespace TUFHelper.Utils
{
    public static class DiffSpriteHelper
    {
        public const string PATH_TO_DIFF_SPRITES = "Assets/TUFHelper/Assets/Sprites/DiffIcons/"; // https://api.tuforums.com/v2/database/difficulties
        public static readonly Dictionary<int, string> DiffIDRegister = new()
        {
            { 0, "0" },
            { 2355445, "P0" },
            { 1, "P1" },
            { 2, "P2" },
            { 3, "P3" },
            { 4, "P4" },
            { 5, "P5" },
            { 6, "P6" },
            { 7, "P7" },
            { 8, "P8" },
            { 9, "P9" },
            { 10, "P10" },
            { 11, "P11" },
            { 12, "P12" },
            { 13, "P13" },
            { 14, "P14" },
            { 15, "P15" },
            { 16, "P16" },
            { 17, "P17" },
            { 18, "P18" },
            { 19, "P19" },
            { 20, "P20" },
            { 21, "G1" },
            { 22, "G2" },
            { 23, "G3" },
            { 24, "G4" },
            { 25, "G5" },
            { 26, "G6" },
            { 27, "G7" },
            { 28, "G8" },
            { 29, "G9" },
            { 30, "G10" },
            { 31, "G11" },
            { 32, "G12" },
            { 33, "G13" },
            { 34, "G14" },
            { 35, "G15" },
            { 36, "G16" },
            { 37, "G17" },
            { 38, "G18" },
            { 39, "G19" },
            { 40, "G20" },
            { 41, "U1" },
            { 42, "U2" },
            { 43, "U3" },
            { 44, "U4" },
            { 45, "U5" },
            { 46, "U6" },
            { 47, "U7" },
            { 48, "U8" },
            { 49, "U9" },
            { 50, "U10" },
            { 51, "U11" },
            { 52, "U12" },
            { 53, "U13" },
            { 54, "U14" },
            { 55, "U15" },
            { 56, "U16" },
            { 57, "U17" },
            { 58, "U18" },
            { 59, "U19" },
            { 60, "U20" },
            { 1004, "Gimmick" },
            { 10006123, "U13J" },
            { 1003, "Marathon" },

            { 10100, "Qq" },

            { 61, "GQ0 (G1~G4)" },
            { 62, "GQ1 (G5~G8)" },
            { 63, "GQ2 (G9~G12)" },
            { 64, "GQ3 (G13~G16)" },
            { 65, "GQ4 (G17~G20)" },

            { 10010, "UQ0 (U1~U4)" },
            { 10011, "UQ1 (U5~U8)" },
            { 10002, "UQ2 (U9~U12)" },
            { 10004, "UQ3 (U13~U16)" },
            { 10006, "UQ4 (U17~U20)" },

            { 10101, "Impossible"},
            { 1000, "Censored" },
            { 12314234, "U1J" },
            { 3434123, "U5J"},
            { 3412343, "U6J" }, 
            { 103293, "U7J" },
            { 423142314, "U9J" },
            { 12312341, "U11J" },
            { 42314234, "U14J" },
            { 3452345, "U15J" },
            { 412342342, "U15M" },
        };
        public static readonly Dictionary<int, string> DiffColors = new()
        {
            { 0, "#ffffff" },
            { 1, "#0099ff" },
            { 2, "#00a2ff" },
            { 3, "#00aaff" },
            { 4, "#00b2ff" },
            { 5, "#00bbff" },
            { 6, "#00c3ff" },
            { 7, "#00ccff" },
            { 8, "#00ddff" },
            { 9, "#00e5ff" },
            { 10, "#00eeff" },
            { 11, "#00ffff" },
            { 12, "#00ffe8" },
            { 13, "#00ffd0" },
            { 14, "#00ffb8" },
            { 15, "#00ffaa" },
            { 16, "#00ff88" },
            { 17, "#00ff70" },
            { 18, "#00ff48" },
            { 19, "#00ff30" },
            { 20, "#44ff15" },
            { 21, "#F2A700" },
            { 22, "#F09E08" },
            { 23, "#EE9510" },
            { 24, "#ED8C18" },
            { 25, "#EB8420" },
            { 26, "#EA7B28" },
            { 27, "#E87230" },
            { 28, "#E66938" },
            { 29, "#E56040" },
            { 30, "#E35848" },
            { 31, "#E14F4F" },
            { 32, "#E04657" },
            { 33, "#DE3D5F" },
            { 34, "#DC3467" },
            { 35, "#DB2C6F" },
            { 36, "#D92377" },
            { 37, "#D71A7F" },
            { 38, "#D61187" },
            { 39, "#D4088F" },
            { 40, "#D20097" },
            { 41, "#7B4FB2" },
            { 42, "#744AA8" },
            { 43, "#6E469F" },
            { 44, "#674295" },
            { 45, "#613E8C" },
            { 46, "#5A3A83" },
            { 47, "#543679" },
            { 48, "#4D3170" },
            { 49, "#472D67" },
            { 50, "#40295D" },
            { 51, "#3A2554" },
            { 52, "#33214A" },
            { 53, "#2D1D41" },
            { 54, "#261838" },
            { 55, "#20142E" },
            { 56, "#191025" },
            { 57, "#130C1C" },
            { 58, "#0C0812" },
            { 59, "#060409" },
            { 60, "#000000" },
            { 61, "#f1a105" },
            { 62, "#eb7b29" },
            { 63, "#e3554a" },
            { 64, "#c0345e" },
            { 65, "#d61088" },
            { 1000, "#434343" },
            { 1003, "#ffffff" },
            { 1004, "#ffffff" },
            { 10002, "#2f2b36" },
            { 10003, "#241f1f" },
            { 10004, "#7e0000" },
            { 10005, "#000000" },
            { 10006, "#fffefe" },
            { 10010, "#7149a4" },
            { 10011, "#3f2067" },
            { 10100, "#ffffff" },
            { 10101, "#ceadff" },
            { 103293, "#543679" },
            { 2355445, "#ffffff" },
            { 3412343, "#5A3A83" }
        };


        //public static readonly Dictionary<string, double> DiffBaseScore = new()
        //{
        //    { "Gimmick", 0},
        //    { "U13J", 0},
        //    { "U7J", 0 },
        //    { "Marathon" , 0 },
        //    { "Impossible" , 0},
        //    { "Censored" , 0 },
        //    { "0" , 0},
        //    { "P0", 0 },
        //    { "P1" , 0.1},
        //    { "P2" , 0.2 },
        //    { "P3" , 0.3 },
        //    { "P4" , 0.4 },
        //    { "P5" , 0.5 },
        //    { "P6" , 0.6 },
        //    { "P7" , 0.7 },
        //    { "P8" , 0.8 },
        //    { "P9" , 0.9 },
        //    { "P10" , 1 },
        //    { "P11" , 2 },
        //    { "P12" , 3 },
        //    { "P13" , 5 },
        //    { "P14" , 10 },
        //    { "P15" , 15 },
        //    { "P16" , 20 },
        //    { "P17" , 30 },
        //    { "P18" , 45 },
        //    { "P19" , 60 },
        //    { "P20" , 75 },
        //    { "G1" , 100 },
        //    { "G2" , 110 },
        //    { "G3" , 120 },
        //    { "G4" , 130 },
        //    { "G5" , 140 },
        //    { "G6" , 150 },
        //    { "G7" , 160 },
        //    { "G8" , 170 },
        //    { "G9" , 180 },
        //    { "G10" , 190 },
        //    { "G11" , 200 },
        //    { "G12" , 210 },
        //    { "G13" , 220 },
        //    { "G14" , 230 },
        //    { "G15" , 240 },
        //    { "G16" , 250 },
        //    { "G17" , 275 },
        //    { "G18" , 300 },
        //    { "G19" , 350 },
        //    { "G20" , 425 },
        //    { "U1" , 500 },
        //    { "U2" , 600 },
        //    { "U3" , 700 },
        //    { "U4" , 850 },
        //    { "U5" , 1000 },
        //    { "U6" , 1300 },   
        //    { "U7" , 1600 },   
        //    { "U8" , 1800 },
        //    { "U9" , 2000 },
        //    { "U10" , 2500 },
        //    { "U11" , 3000 },
        //    { "U12" , 4000 },
        //    { "U13" , 0 },
        //    { "U14" , 0 },
        //    { "U15" , 0 },
        //    { "U16" , 0 },
        //    { "U17" , 0 },
        //    { "U18" , 0 },
        //    { "U19" , 0 },
        //    { "U20" , 0 },
        //    { "U15M", 0 },

        //    { "GQ0 (G1~G4)", 0 },
        //    { "GQ1 (G5~G8)", 0 },
        //    { "GQ2 (G9~G12)", 0 },
        //    { "GQ3 (G13~G16)", 0 },
        //    { "GQ4 (G17~G20)", 0 },

        //    { "UQ0 (U1~U4)", 0 },
        //    { "UQ1 (U5~U8)", 0 },
        //    { "UQ2 (U9~U12)", 0 },
        //    { "UQ3 (U13~U16)", 0 },
        //    { "UQ4 (U17~U20)", 0 },

        //};

        public static Dictionary<string, int> GetReversedDiffIDRegister()
        {
            Dictionary<string, int> dictionary = new();
            foreach (var keyValue in DiffIDRegister)
            {
                dictionary.Add(keyValue.Value, keyValue.Key);
            }
            return dictionary;
        }
        public static string GetColorFromId(int id)
        {
            if (DiffColors.TryGetValue(id, out string val))
            {
                return val;
            }
            else
            {
                return "#ffffff";
            }
        }
        public static string GetSpriteFromId(int id)
        {
            try
            {
                if (DiffIDRegister.ContainsKey(id))
                {
                    return $"{PATH_TO_DIFF_SPRITES}{DiffIDRegister[id]}.png";
                }
                else return $"{PATH_TO_DIFF_SPRITES}Unknown.png";
            }
            catch (Exception e)
            {
                Main.Logger.LogException(e);
                return "";
            }
        }
        public static bool IsSpecialDiff(string diff)
        {
            string diffStr = diff;
            if (IsQuantumDiff(diff)) return true;
            if (diffStr == "Gimmick" || diffStr == "P0") return true;
            if (diffStr.StartsWith("P") || diffStr.StartsWith("G") || (diffStr.StartsWith("U") && !diffStr.EndsWith("J") && !diffStr.EndsWith("M"))) return false;
            else return true;
        }
        public static bool IsSpecialDiff(int diff)
        {
            string diffStr = DiffIDRegister[diff];
            return IsSpecialDiff(diffStr);
        }
        public static bool IsQuantumDiff(string diff)
        {
            if (string.IsNullOrEmpty(diff)) return false;

            return diff.StartsWith("GQ")
                || diff.StartsWith("UQ")
                || diff.StartsWith("Q");
        }

        public static bool IsQuantumDiff(int diff)
        {
            string diffStr = DiffIDRegister[diff];
            return IsQuantumDiff(diffStr);
        }

        public static string[] GetQuantumDiffs()
        {
            List<string> diffs = new();
            foreach (var pkv in DiffIDRegister)
            {
                if (IsQuantumDiff(pkv.Value)) diffs.Add(pkv.Value);
            }

            return diffs.ToArray();
        }
    }
}