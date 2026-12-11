namespace LauncherDoRafa;

/// <summary>
/// Os caches de shaders que ficam FORA do launcher, no perfil do Windows: o do DirectX (D3DSCache) e os do driver da
/// placa de vídeo (NVIDIA, AMD, Intel). É para onde o pessoal olha quando o disco enche (pedido do Discord, 11/12/2026:
/// "aonde limpa o cache": um D3DSCache de 13,9 GB e um NVIDIA de 2 GB em AppData\Local). São de todos os jogos do PC, não
/// só deste: apagar é seguro (é o que a Limpeza de Disco do Windows faz em "Cache de sombreador DirectX"), mas cada jogo
/// monta os shaders dele de novo na próxima vez. Só pastas de cache conhecidas: nada de Temp, nem a pasta inteira do driver.
/// </summary>
public static class SystemCaches
{
    /// <summary>As pastas de cache (existam ou não), a partir de AppData\Local e AppData\LocalLow.</summary>
    public static List<string> Candidates(string local, string? localLow)
    {
        var list = new List<string>();
        if (local is { Length: > 0 })
        {
            list.Add(Path.Combine(local, "D3DSCache"));
            foreach (var d in new[] { "DXCache", "GLCache" }) list.Add(Path.Combine(local, "NVIDIA", d));
            list.Add(Path.Combine(local, "NVIDIA Corporation", "NV_Cache"));
            foreach (var d in new[] { "DxCache", "DxcCache", "Dx9Cache", "VkCache", "GLCache", "OglCache" }) list.Add(Path.Combine(local, "AMD", d));
            list.Add(Path.Combine(local, "Intel", "ShaderCache"));
        }
        if (localLow is { Length: > 0 })
        {
            list.Add(Path.Combine(localLow, "NVIDIA", "PerDriverVersion", "DXCache"));
            list.Add(Path.Combine(localLow, "Intel", "ShaderCache"));
        }
        return list;
    }

    /// <summary>As que existem neste PC.</summary>
    public static List<string> Dirs()
    {
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var low = local is { Length: > 0 } && Path.GetDirectoryName(local.TrimEnd('\\', '/')) is { } appData ? Path.Combine(appData, "LocalLow") : null;
            return Candidates(local, low).Where(Directory.Exists).ToList();
        }
        catch { return []; }
    }
}
