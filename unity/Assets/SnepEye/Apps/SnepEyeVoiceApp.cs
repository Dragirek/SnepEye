using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SnepEye
{
    /// <summary>
    /// Application « Changeur de voix » : modifie ta voix (hauteur, robot, écho, réverbération, filtres, porte de bruit, compresseur) avec des présélections
    /// et la visualisation du son. Le micro, les enceintes et le moteur se choisissent avec la roue de la fenêtre. Tout le traitement est fait par
    /// SnepEyeAudio.exe, lancé seulement quand une application de son est ouverte.
    /// </summary>
    public class SnepEyeVoiceApp : SnepEyeAppWindow
    {
        static readonly string[] TabNames = { "Preselections", "Base", "Voix", "Espace", "Filtres" };
        static readonly string[] TabKeys = { "presets", "base", "fx", "space", "filter" };
        int tab;
        SnepEyeSpectrum specIn, specOut;
        SnepEyeMeterBar barIn, barOut;

        public SnepEyeVoiceApp(SnepEyeDock d) : base(d, "voice", "Changeur de voix", "mic", "Voix modifiee (hauteur, robot, echo, filtres...) avec presets et vision du son", 680f) { }

        public override bool UsesMic { get { return true; } }
        public override bool UsesOutput { get { return true; } }

        protected override void OnRebuildStart() { specIn = specOut = null; barIn = barOut = null; }

        protected override void BuildMain()
        {
            var a = SnepEyeAudio.Instance;
            if (a == null) { Lbl("Audio indisponible", 40, 22); return; }
            Tabs(TabNames, tab, t => tab = t);
            if (tab == 0) Presets(a);
            else Sliders(a, TabKeys[tab]);

            // visualisation du son : micro (avant effets) et sortie (tout ce qui sort sur les enceintes)
            Space(4f);
            float cy = RowY(26f);
            SnepEyeVrUi.Label(content, "Micro", new Vector2(-IW * 0.25f, cy), new Vector2(IW * 0.5f, 26f), 19);
            SnepEyeVrUi.Label(content, "Sortie", new Vector2(IW * 0.25f, cy), new Vector2(IW * 0.5f, 26f), 19);
            float cy2 = RowY(90f);
            specIn = SnepEyeSpectrum.Make(content, new Vector2(-IW * 0.25f - 2f, cy2), new Vector2(IW * 0.5f - 6f, 90f), 32);
            specOut = SnepEyeSpectrum.Make(content, new Vector2(IW * 0.25f + 2f, cy2), new Vector2(IW * 0.5f - 6f, 90f), 32);
            float cy3 = RowY(26f);
            barIn = SnepEyeMeterBar.Make(content, new Vector2(-IW * 0.25f - 2f, cy3), new Vector2(IW * 0.5f - 6f, 26f));
            barOut = SnepEyeMeterBar.Make(content, new Vector2(IW * 0.25f + 2f, cy3), new Vector2(IW * 0.5f - 6f, 26f));
        }

        void Presets(SnepEyeAudio a)
        {
            if (!a.Enabled) EngineRow();   // le micro et les enceintes se choisissent avec la roue de la fenetre
            ToggleRow("Effets de voix", () => a.GetVoice("on", 1f) > 0.5f, v => a.SetVoice("on", v ? 1f : 0f));
            if (a.data.inDev == "off") Para("Choisis ton micro avec la roue de cette fenetre.", 30, 19);
            Section("Preselections");
            var items = new List<object>();
            for (int i = 0; i < 4; i++) { int k = i; items.Add(SnepEyeAudio.PresetNames[i]); items.Add((Action)(() => { a.ApplyPreset(k); Refresh(); })); }
            BtnRow(48f, 21, items.ToArray());
            items.Clear();
            for (int i = 4; i < SnepEyeAudio.PresetNames.Length; i++) { int k = i; items.Add(SnepEyeAudio.PresetNames[i]); items.Add((Action)(() => { a.ApplyPreset(k); Refresh(); })); }
            BtnRow(48f, 21, items.ToArray());
        }

        void Sliders(SnepEyeAudio a, string tabKey)
        {
            if (tabKey == "base")
            {
                var g = Lbl("", 28, 19);
                refreshers.Add(() => g.text = SnepEyeLoc.T("Porte de bruit : ") + SnepEyeLoc.T(a.Meters.GateOpen ? "ouverte" : "fermee"));
                ToggleRow("Porte de bruit", () => a.GetVoice("gate", 1f) > 0.5f, v => a.SetVoice("gate", v ? 1f : 0f), 48f, 22);
                ToggleRow("Compresseur", () => a.GetVoice("comp", 1f) > 0.5f, v => a.SetVoice("comp", v ? 1f : 0f), 48f, 22);
            }
            foreach (var k in SnepEyeAudio.VoiceKeys)
            {
                if (k.tab != tabKey) continue;
                var kk = k;
                SliderRow(kk.label, kk.min, kk.max, () => a.GetVoice(kk.key, kk.def), v => a.SetVoice(kk.key, v), v => Fmt(kk.fmt, kk.fmt.Contains("%") ? v * 100f : v), 54f, kk.key == "crush");
            }
        }

        protected override void OnTick()
        {
            var a = SnepEyeAudio.Instance;
            if (a == null || !a.Online || specIn == null) return;
            a.WantMeters();
            var m = a.Meters;
            specIn.Set(m.specIn);
            specOut.Set(m.specOut);
            barIn.SetPeak(m.peak[0]);
            barOut.SetPeak(Mathf.Max(m.peak[4], m.peak[5]));
        }
    }
}
