# Rebuild the friendly aura entry/leave chimes: soft rising or falling bell pairs,
# deliberately unlike the square hazard transition beeps.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$audioRoot = Join-Path (Split-Path $PSScriptRoot -Parent) 'assets/audio/hazard'
Add-Type -TypeDefinition @'
using System;
using System.IO;
public static class AuraCueGenerator {
    const int Rate = 44100;
    static void Write(string path, double[] samples, double rms) {
        double energy = 0, peak = 0;
        foreach (double x in samples) { energy += x*x; peak = Math.Max(peak, Math.Abs(x)); }
        double gain = Math.Min(rms / Math.Sqrt(energy / samples.Length), .6 / peak);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using (var writer = new BinaryWriter(File.Create(path))) {
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + samples.Length * 2);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
            writer.Write((short)1); writer.Write((short)1); writer.Write(Rate); writer.Write(Rate * 2);
            writer.Write((short)2); writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(samples.Length * 2);
            foreach (double x in samples) writer.Write((short)Math.Round(x * gain * 32767));
        }
    }
    // A sine bell with a quiet octave partial, a 4 ms attack and exponential decay.
    static void Bell(double[] buffer, double start, double frequency, double level) {
        int offset = (int)(start * Rate);
        for (int i = offset; i < buffer.Length; i++) {
            double t = (double)(i - offset) / Rate;
            double envelope = Math.Min(1, t / .004) * Math.Exp(-t / .07);
            double tone = Math.Sin(2 * Math.PI * frequency * t) + .25 * Math.Sin(2 * Math.PI * frequency * 2 * t) * Math.Exp(-t / .03);
            buffer[i] += level * envelope * tone;
        }
    }
    static double[] Pair(double first, double second) {
        var samples = new double[(int)(Rate * .3)];
        Bell(samples, 0, first, .8);
        Bell(samples, .075, second, 1);
        // Fade the last 20 ms so the tail never clicks.
        int fade = (int)(Rate * .02);
        for (int i = 0; i < fade; i++) samples[samples.Length - 1 - i] *= (double)i / fade;
        return samples;
    }
    public static void Generate(string root) {
        // G5 to C6 rising on entry; the reverse on leaving.
        Write(Path.Combine(root, "aura_enter.wav"), Pair(783.99, 1046.50), .1);
        Write(Path.Combine(root, "aura_leave.wav"), Pair(1046.50, 783.99), .1);
    }
}
'@
[AuraCueGenerator]::Generate($audioRoot)
Write-Host "Generated friendly aura entry/leave chimes in $audioRoot"
