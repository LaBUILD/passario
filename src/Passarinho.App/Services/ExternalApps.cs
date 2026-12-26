using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Passarinho.App.Services;

/// <summary>
/// Apps de música instalados no PC, para abrir os resultados neles em vez do navegador.
/// - ytm-rs (YouTube Music nativo): o instalador registra o protocolo "ytm-rs" apontando para o exe;
///   o app aceita um link de música do YouTube Music como argumento e repassa para a janela já aberta.
/// - Spotify: registra o protocolo "spotify:" (vale também para a versão da Microsoft Store).
/// </summary>
public static class ExternalApps
{
    private const int ASSOCF_IS_PROTOCOL = 0x1000;
    private const int ASSOCSTR_EXECUTABLE = 2;
    private const int ASSOCSTR_FRIENDLYAPPNAME = 4;

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryString(int flags, int str, string assoc, string? extra, StringBuilder? output, ref uint length);

    /// <summary>Programa que abre um protocolo (ex.: "spotify"), ou null se nenhum está registrado.</summary>
    private static string? ProtocolHandler(string protocol, int what = ASSOCSTR_EXECUTABLE)
    {
        try
        {
            uint len = 1024;
            var sb = new StringBuilder((int)len);
            int hr = AssocQueryString(ASSOCF_IS_PROTOCOL, what, protocol, null, sb, ref len);
            return hr == 0 && sb.Length > 0 ? sb.ToString() : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Caminho do ytm-rs.exe, ou null se não estiver instalado.</summary>
    public static string? YtmRsPath
    {
        get
        {
            var registered = ProtocolHandler("ytm-rs");
            if (registered != null && File.Exists(registered) &&
                Path.GetFileName(registered).Equals("ytm-rs.exe", StringComparison.OrdinalIgnoreCase))
                return registered;
            // instalação sem o protocolo registrado: lugares padrão do instalador
            foreach (var dir in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + @"\Programs\ytm-rs",
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + @"\ytm-rs",
                     })
            {
                var exe = Path.Combine(dir, "ytm-rs.exe");
                if (File.Exists(exe)) return exe;
            }
            return null;
        }
    }

    /// <summary>
    /// Spotify instalado: o protocolo spotify: registrado (a versão da Microsoft Store não tem um exe comum,
    /// então também vale o nome do app) ou o Spotify.exe na pasta padrão.
    /// </summary>
    public static bool SpotifyInstalled =>
        ProtocolHandler("spotify") != null ||
        ProtocolHandler("spotify", ASSOCSTR_FRIENDLYAPPNAME) != null ||
        File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Spotify", "Spotify.exe"));

    /// <summary>Abre um link de música no ytm-rs. Retorna false se não conseguiu.</summary>
    public static bool OpenInYtmRs(string? link)
    {
        var exe = YtmRsPath;
        if (exe == null) return false;
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
            if (link != null) psi.ArgumentList.Add(link);
            Process.Start(psi)?.Dispose();
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Abre um link spotify:... no app. Retorna false se não conseguiu.</summary>
    public static bool OpenInSpotify(string spotifyUri)
    {
        if (!SpotifyInstalled) return false;
        try
        {
            Process.Start(new ProcessStartInfo(spotifyUri) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch
        {
            return false;
        }
    }
}
