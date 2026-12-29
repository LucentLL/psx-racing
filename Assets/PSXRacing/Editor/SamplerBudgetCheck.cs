using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE SAMPLER BUDGET (12-07, coordinator). A D3D11 pixel shader has 16 sampler states (s0-s15). PSX/Lit's
    /// PSX_HD PSX_ROCKFACE fragment variants went over in PC103 (bridge shade v3's _PSXSkyOpenMap) and shipped
    /// uncompiled through PC105 (four "Shader error ... maximum ps_4_0/ps_5_0 sampler register index (16)
    /// exceeded" lines in the player build's log). This compiles PSX/Lit's heavy fragment variants for D3D11
    /// (and GLES3 for the phone's) and lists each one's samplers from its DXBC (the RDEF chunk), so a change
    /// that adds a texture to PSX/Lit can be checked before a build:
    ///   -executeMethod PSXRacing.EditorTools.SamplerBudgetCheck.Run
    ///   PSX_SAMPLER_OUT = the report (default: the project's folder, sampler_budget.txt)
    ///   PSX_SAMPLER_SET = all (default: every material kind x HD x ground x sky x instancing) | rock (the rock
    ///                     and ground variants only) | look (the UPTOWN LOOK's and the night air's only)
    /// Ends with "SAMPLER BUDGET OK" (every variant compiled) or "SAMPLER BUDGET FAIL n".
    /// </summary>
    public static class SamplerBudgetCheck
    {
        public static void Run()
        {
            string outPath = Environment.GetEnvironmentVariable("PSX_SAMPLER_OUT");
            if (string.IsNullOrEmpty(outPath)) outPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "sampler_budget.txt");
            string set = Environment.GetEnvironmentVariable("PSX_SAMPLER_SET") ?? "all";
            var log = new StringBuilder();
            log.Append($"SAMPLER BUDGET PSX/Lit pass 0 fragment, {DateTime.Now:yyyy-MM-dd HH:mm}, set {set}\n");
            int fails = 0, runs = 0;
            try
            {
                var sh = Shader.Find("PSX/Lit");
                if (sh == null) { log.Append("PSX/Lit not found\n"); fails++; }
                else
                {
                    var pass = ShaderUtil.GetShaderData(sh).GetSubshader(0).GetPass(0);
                    var kinds = set == "rock" ? new[] { "" } : set == "look" ? new[] { "PSX_FACADE", "PSX_FACADE+PSX_UPTOWN_LOOK", "PSX_FACADE+PSX_CLT_AIR", "PSX_CLT_AIR" } : new[] { "", "PSX_FACADE", "PSX_FACADE+PSX_UPTOWN_LOOK", "PSX_FACADE+PSX_CLT_AIR", "PSX_CLT_AIR", "PSX_ATLAS_RECT", "PSX_FURNITURE" };
                    var grounds = new[] { "", "PSX_GROUNDBLEND", "PSX_ROCKFACE", "PSX_GROUNDBLEND+PSX_ROCKFACE" };
                    foreach (var kind in kinds)
                    foreach (var ground in grounds)
                    {
                        if (kind.Length > 0 && ground.Length > 0) continue;   // the facade, atlas and furniture are no ground
                        foreach (var hd in new[] { "", "PSX_HD" })
                        foreach (var sky in new[] { "", "PSX_SKYVIS" })
                        foreach (var inst in new[] { "", "PROCEDURAL_INSTANCING_ON" })
                        foreach (var fade in new[] { "", "PSX_LODFADE" })
                        {
                            if (inst.Length > 0 && kind.Contains("PSX_CLT_AIR")) continue;   // (CharlotteAir.Wears: nothing drawn in instances)
                            var kw = new List<string>();
                            foreach (var part in new[] { kind, ground, hd, sky, inst, fade })
                                if (part.Length > 0) kw.AddRange(part.Split('+'));
                            var plats = new List<ShaderCompilerPlatform> { ShaderCompilerPlatform.D3D };
                            // the phone's API for its own heaviest variants: no HD there (TextureHD.Want is PC only) and no
                            // procedural instancing. (GLES3 goes through the same fxc, so its HD rock face fails the same
                            // 16 - harmless while a phone never asks for PSX_HD; the D3D fix does not cover GLES3.)
                            if (inst.Length == 0 && fade.Length == 0 && hd.Length == 0) plats.Add(ShaderCompilerPlatform.GLES3x);
                            foreach (var plat in plats)
                            {
                                var bt = plat == ShaderCompilerPlatform.D3D ? BuildTarget.StandaloneWindows64 : BuildTarget.Android;
                                var info = pass.CompileVariant(ShaderType.Fragment, kw.ToArray(), plat, bt, true);
                                runs++;
                                var line = new StringBuilder($"{(plat == ShaderCompilerPlatform.D3D ? "D3D  " : "GLES3")} [{string.Join(" ", kw)}] ");
                                int errs = 0;
                                if (info.Messages != null)
                                    foreach (var m in info.Messages)
                                        if (m.severity == ShaderCompilerMessageSeverity.Error) { errs++; if (errs <= 2) line.Append($"[{m.message} {Path.GetFileName(m.file)}:{m.line}] "); }
                                if (!info.Success || errs > 0) { fails++; line.Append($"FAIL errors {errs}"); }
                                else if (plat == ShaderCompilerPlatform.D3D && info.ShaderData != null)
                                {
                                    var s = Samplers(info.ShaderData, out int maxSlot);
                                    line.Append($"ok samplers {s.Count} (max s{maxSlot}){(maxSlot >= 14 ? " NEAR THE LIMIT" : "")}{NamesOf(info)}");
                                }
                                else line.Append("ok");
                                log.Append(line).Append('\n');
                                File.WriteAllText(outPath, log.ToString());
                            }
                        }
                    }
                }
                // every other shader that reads the sun / sky maps (PSXSunShadow.cginc), each pass with no keywords
                foreach (var name in new[] { "PSX/Lit", "PSX/ShadowCaster", "PSX/CarPaint", "PSX/Cabin", "PSX/CarLens", "PSX/LitTransparent", "PSX/Water" })
                {
                    var other = Shader.Find(name);
                    if (other == null) { log.Append($"{name}: not in the project\n"); continue; }
                    var sub = ShaderUtil.GetShaderData(other).GetSubshader(0);
                    for (int pi = 0; pi < sub.PassCount; pi++)
                    {
                        var p = sub.GetPass(pi);
                        var line = new StringBuilder($"D3D   {name} pass {pi} ({p.Name}) ");
                        foreach (var st in new[] { ShaderType.Vertex, ShaderType.Fragment })
                        {
                            var info = p.CompileVariant(st, new string[0], ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64, true);
                            runs++;
                            int errs = 0;
                            if (info.Messages != null)
                                foreach (var m in info.Messages)
                                    if (m.severity == ShaderCompilerMessageSeverity.Error) { errs++; if (errs <= 2) line.Append($"[{m.message} {Path.GetFileName(m.file)}:{m.line}] "); }
                            if (!info.Success || errs > 0) { fails++; line.Append($"{st} FAIL errors {errs} "); }
                            else
                            {
                                line.Append($"{st} ok");
                                if (st == ShaderType.Fragment && info.ShaderData != null) { var s = Samplers(info.ShaderData, out int mx); line.Append($" samplers {s.Count} (max s{mx})"); }
                                line.Append(' ');
                            }
                        }
                        log.Append(line).Append('\n');
                        File.WriteAllText(outPath, log.ToString());
                    }
                }
            }
            catch (Exception e) { log.Append("EXCEPTION " + e + "\n"); fails++; }
            log.Append(fails == 0 ? $"SAMPLER BUDGET OK ({runs} compiles)\n" : $"SAMPLER BUDGET FAIL {fails} of {runs}\n");
            File.WriteAllText(outPath, log.ToString());
            Debug.Log("[SamplerBudget] " + (fails == 0 ? "OK" : "FAIL " + fails) + " -> " + outPath);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>The samplers a DXBC program declares: its dcl_sampler instructions (opcode 90) in the SHEX / SHDR
        /// token stream, as "s#" (Unity strips the RDEF chunk that would name them; NamesOf reads Unity's own
        /// binding table when it has one).</summary>
        static List<string> Samplers(byte[] b, out int maxSlot)
        {
            var list = new List<string>();
            maxSlot = -1;
            for (int i = 0; i + 32 < b.Length; i++)
            {
                if (b[i] != 'D' || b[i + 1] != 'X' || b[i + 2] != 'B' || b[i + 3] != 'C') continue;
                int n = BitConverter.ToInt32(b, i + 28);
                for (int c = 0; c < n && i + 32 + 4 * c + 4 <= b.Length; c++)
                {
                    int off = i + BitConverter.ToInt32(b, i + 32 + 4 * c);
                    if (off < 0 || off + 16 > b.Length) break;
                    string cc = Encoding.ASCII.GetString(b, off, 4);
                    if (cc != "SHEX" && cc != "SHDR") continue;
                    int d = off + 8;
                    int end = Math.Min(b.Length, d + BitConverter.ToInt32(b, off + 4));
                    end = Math.Min(end, d + 4 * BitConverter.ToInt32(b, d + 4));
                    int p = d + 8;
                    while (p + 4 <= end)
                    {
                        uint t = BitConverter.ToUInt32(b, p);
                        int op = (int)(t & 0x7FF);
                        int len = op == 53 ? BitConverter.ToInt32(b, p + 4) : (int)((t >> 24) & 0x7F);
                        if (len <= 0) break;
                        if (op == 90 && p + 12 <= end)
                        {
                            uint operand = BitConverter.ToUInt32(b, p + 4);
                            int q = p + 8 + ((operand & 0x80000000u) != 0 ? 4 : 0);
                            int slot = BitConverter.ToInt32(b, q);
                            list.Add("s" + slot);
                            if (slot > maxSlot) maxSlot = slot;
                        }
                        p += len * 4;
                    }
                    return list;
                }
            }
            return list;
        }

        /// <summary>Unity's binding table for a compiled variant, where this editor has one (TextureBindings:
        /// name and sampler index), read by reflection so a change of API costs the names and not the check.</summary>
        static string NamesOf(object info)
        {
            try
            {
                var t = info.GetType();
                object tb = (object)t.GetProperty("TextureBindings")?.GetValue(info) ?? t.GetField("TextureBindings")?.GetValue(info);
                if (!(tb is Array arr) || arr.Length == 0) return "";
                var sb = new StringBuilder();
                foreach (var e in arr)
                {
                    var et = e.GetType();
                    object Get(string m) => (object)et.GetProperty(m)?.GetValue(e) ?? et.GetField(m)?.GetValue(e);
                    sb.Append($" {Get("Name")}(t{Get("Index")}/s{Get("SamplerIndex")})");
                }
                return " |" + sb;
            }
            catch (Exception ex) { return " | names: " + ex.GetType().Name; }
        }
    }
}
