# Rebuild the original inside-tone bank and exit pointer. Existing Grimdark sizzles/bed are untouched.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$audioRoot = Join-Path (Split-Path $PSScriptRoot -Parent) 'assets/audio/hazard'
Add-Type -TypeDefinition @'
using System;
using System.IO;
public static class HazardCueGenerator {
    const int Rate = 44100;
    static void Write(string path, double[] samples, double rms) {
        double energy = 0, peak = 0;
        foreach (double x in samples) { energy += x*x; peak = Math.Max(peak, Math.Abs(x)); }
        double gain = Math.Min(rms / Math.Sqrt(energy / samples.Length), .95 / peak);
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
    public static void Generate(string root) {
        string[] directions = { "north", "south", "east", "west" };
        double[] frequencies = { 1234, 426, 834, 834 };
        for (int d = 0; d < 4; d++) {
            var samples = new double[Rate * 4];
            for (int i = 0; i < samples.Length; i++) {
                double t = (double)i / Rate;
                // Integer carrier/modulation periods make a seamless four-second loop.
                double phase = 2 * Math.PI * frequencies[d] * t + 4 * Math.Sin(2 * Math.PI * 4 * t);
                samples[i] = (Math.Sin(phase) + .28 * Math.Sin(3 * phase))
                    * (.8 + .2 * Math.Cos(2 * Math.PI * 2 * t));
            }
            Write(Path.Combine(root, "inside", directions[d] + ".wav"), samples, .1);
        }
        // 440 Hz base, played at 0.5..2 pitch: Grimdark's 220..880 Hz compass range.
        var pointer = new double[(int)(Rate * .09)];
        for (int i = 0; i < pointer.Length; i++) {
            double t = (double)i / Rate;
            double triangle = 2 / Math.PI * Math.Asin(Math.Sin(2 * Math.PI * 440 * t));
            pointer[i] = triangle * Math.Min(1, t / .01) * (1 - (double)i / pointer.Length);
        }
        Write(Path.Combine(root, "exit-pointer.wav"), pointer, .1);
    }
}
'@
[HazardCueGenerator]::Generate($audioRoot)
Write-Host "Generated four inside warbles and one exit pointer in $audioRoot"
