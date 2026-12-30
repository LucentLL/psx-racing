using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE WORD ONLY AS IT LIES ON THE ROAD (LANES 145, 12-30)
    //  The owner: "the turn lane arrows and "only" lettering all looks very poor compared to the high quality road textures and road lines".
    //  The game's word was four square boxes, 8.7 ft wide. The painted one is 8 ft high and 5.9 ft wide in the federal manual (MUTCD, Figure 3B-23) and
    //  7 ft wide on Charlotte's streets: 26 words on the overhead photographs laid over each other (tools/city/roadpaint/onlystack.py, onlyfit.py) say letters
    //  16 in wide, 7 in apart, upright strokes 4 in and lying strokes 12 in (the letters are drawn out for a driver, who sees them foreshortened: from the
    //  seat the strokes look alike), a round O, the arms of the Y meeting 0.45 of the way up.
    //  Few faces: every length at which a corner lies cuts the pavement once more: 11 of them here, the boxes had 5.
    //  Off unless PSX_CITY_WORDSHAPE=1: then the word is the old one. The place it takes along the lane is the same (WordH).
    // ======================================================================
    public static partial class CityMeshes
    {
        static readonly bool WordShapeOn = System.Environment.GetEnvironmentVariable("PSX_CITY_WORDSHAPE") == "1";
        const float OwWide = 0.41f, OwUp = 0.11f, OwLie = 0.30f, OwGap = 0.17f, OwArm = 0.125f, OwSlant = 0.06f;

        static void ShapeOnly(List<Vector2[]> into)
        {
            const float H = WordH, half = 0.5f * OwWide, inner = half - OwUp, bend = OwLie + 0.12f;
            float x = -(4f * OwWide + 3f * OwGap) * 0.5f, c = x + half;
            // O: a round cap below and above, two uprights
            float[] y = { 0f, 0.06f, 0.16f, OwLie }, r = { 0.32f * half, 0.66f * half, 0.89f * half, half };
            void Quad(float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3)
            { into.Add(new[] { new Vector2(c + x0, y0), new Vector2(c + x1, y1), new Vector2(c + x2, y2), new Vector2(c + x3, y3) }); }
            for (int k = 0; k < 3; k++)
            {
                Quad(-r[k], y[k], r[k], y[k], r[k + 1], y[k + 1], -r[k + 1], y[k + 1]);
                Quad(-r[k + 1], H - y[k + 1], r[k + 1], H - y[k + 1], r[k], H - y[k], -r[k], H - y[k]);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Quad(s * half, OwLie, s * 0.47f * inner, OwLie, s * inner, bend, s * half, bend);
                Quad(s * half, H - bend, s * inner, H - bend, s * 0.47f * inner, H - OwLie, s * half, H - OwLie);
                Quad(s * half, bend, s * inner, bend, s * inner, H - bend, s * half, H - bend);
            }
            x += OwWide + OwGap;
            // N: two uprights and the slant between them
            GRect(into, x, x + OwUp, 0f, H); GRect(into, x + OwWide - OwUp, x + OwWide, 0f, H);
            into.Add(new[] { new Vector2(x + OwUp, H), new Vector2(x + OwUp + OwSlant, H), new Vector2(x + OwWide - OwUp, 0f), new Vector2(x + OwWide - OwUp - OwSlant, 0f) });
            x += OwWide + OwGap;
            // L
            GRect(into, x, x + OwUp, 0f, H); GRect(into, x + OwUp, x + OwWide, 0f, OwLie);
            x += OwWide + OwGap;
            // Y
            c = x + half; float ym = 0.45f * H;
            GRect(into, c - 0.5f * OwUp, c + 0.5f * OwUp, 0f, ym);
            into.Add(new[] { new Vector2(c - 0.5f * OwUp, ym), new Vector2(c, ym), new Vector2(x + OwArm, H), new Vector2(x, H) });
            into.Add(new[] { new Vector2(c, ym), new Vector2(c + 0.5f * OwUp, ym), new Vector2(x + OwWide, H), new Vector2(x + OwWide - OwArm, H) });
        }
    }
}
