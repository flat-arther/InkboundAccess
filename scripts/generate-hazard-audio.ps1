# Rebuild the exit pointer and its premixed movement-commit warning variant.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$audioRoot = Join-Path (Split-Path $PSScriptRoot -Parent) 'assets/audio/hazard'
Add-Type -TypeDefinition @'
using System;
using System.IO;
public static class HazardCueGenerator {
    const int Rate = 44100;
    static double Write(string path, double[] samples, double rms, double fixedGain = 0) {
        double energy = 0, peak = 0;
        foreach (double x in samples) { energy += x*x; peak = Math.Max(peak, Math.Abs(x)); }
        double gain = fixedGain > 0 ? fixedGain : Math.Min(rms / Math.Sqrt(energy / samples.Length), .95 / peak);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using (var writer = new BinaryWriter(File.Create(path))) {
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + samples.Length * 2);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
            writer.Write((short)1); writer.Write((short)1); writer.Write(Rate); writer.Write(Rate * 2);
            writer.Write((short)2); writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(samples.Length * 2);
            foreach (double x in samples) writer.Write((short)Math.Round(x * gain * 32767));
        }
        return gain;
    }
    public static void Generate(string root) {
        // 440 Hz base, played at 0.5..2 pitch: Grimdark's 220..880 Hz compass range.
        var pointer = new double[(int)(Rate * .09)];
        for (int i = 0; i < pointer.Length; i++) {
            double t = (double)i / Rate;
            double triangle = 2 / Math.PI * Math.Asin(Math.Sin(2 * Math.PI * 440 * t));
            pointer[i] = triangle * Math.Min(1, t / .01) * (1 - (double)i / pointer.Length);
        }
        double gain = Write(Path.Combine(root, "exit-pointer.wav"), pointer, .1);
        var warning = new double[(int)(Rate * .22)];
        Array.Copy(pointer, warning, pointer.Length);
        // Preserve the complete ping, then a 5 ms gap and a distinct 125 ms buzzer.
        // Smooth additive tones replace saturated edges and rapid amplitude chopping.
        var tail = new double[warning.Length - (int)(Rate * .095)];
        double bodyEnergy = 0;
        int bodyCount = 0;
        for (int i = 0; i < tail.Length; i++) {
            double t = (double)i / Rate;
            double attack = Math.Min(1, t / .008);
            double release = Math.Min(1, Math.Max(0, (.125 - t) / .02));
            double envelope = Math.Pow(Math.Sin(attack * Math.PI / 2), 2)
                * Math.Pow(Math.Sin(release * Math.PI / 2), 2);
            // At the lowest directional pitch these remain at 300/454 Hz.
            double buzz = Math.Sin(2 * Math.PI * 600 * t)
                + .3 * Math.Sin(2 * Math.PI * 908 * t)
                + .12 * Math.Sin(2 * Math.PI * 1200 * t);
            tail[i] = buzz * envelope;
            if (t >= .01 && t < .105) { bodyEnergy += tail[i] * tail[i]; bodyCount++; }
        }
        // Retain the previous buzzer's approximately .16 RMS body level.
        double tailGain = .16 / (gain * Math.Sqrt(bodyEnergy / bodyCount));
        for (int i = 0; i < tail.Length; i++)
            warning[(int)(Rate * .095) + i] += tail[i] * tailGain;
        Write(Path.Combine(root, "exit-commit-warning.wav"), warning, .1, gain);
    }
}
'@
[HazardCueGenerator]::Generate($audioRoot)
Write-Host "Generated exit pointer and premixed commit warning in $audioRoot"
