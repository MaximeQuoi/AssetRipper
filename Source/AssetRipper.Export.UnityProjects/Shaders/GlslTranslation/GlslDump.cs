using AssetRipper.SourceGenerated.Classes.ClassID_48;
using AssetRipper.SourceGenerated.Extensions.Enums.Shader;
using System.Text;

namespace AssetRipper.Export.UnityProjects.Shaders.GlslTranslation;

/// <summary>
/// Diagnostic: writes the OpenGL ES programs of each exported shader to the folder named by ASSETRIPPER_DUMP_GLSL.
/// </summary>
internal static class GlslDump
{
	private static readonly string? Folder = Environment.GetEnvironmentVariable("ASSETRIPPER_DUMP_GLSL");

	public static void TryDump(IShader shader)
	{
		if (string.IsNullOrEmpty(Folder) || !shader.Has_ParsedForm())
		{
			return;
		}
		try
		{
			StringBuilder sb = new();
			ShaderBlob.FirstProgramHex = null;
			GPUPlatform platform = GlslShaderTranslator.GetGlesPlatform(shader) ?? GPUPlatform.Gles3x;
			Dictionary<int, byte[]> entries = ShaderBlob.ReadEntries(shader, platform);
			sb.Append($"// Shader {shader.ParsedForm.Name}: {entries.Count} {platform} entries, platforms {string.Join(",", shader.Platforms)}{(ShaderBlob.LastError is null ? "" : " ERROR " + ShaderBlob.LastError)}\n");
			foreach (var subShader in shader.ParsedForm.SubShaders)
			{
				foreach (var pass in subShader.Passes)
				{
					foreach ((string stage, var program) in new[] { ("vertex", pass.ProgVertex), ("fragment", pass.ProgFragment) })
					{
						foreach ((int index, IReadOnlyList<string> indexedKeywords) in GlslShaderTranslator.GetSubPrograms(shader, program, platform))
						{
							BlobSubProgram? parsed = entries.TryGetValue(index, out byte[]? entry) ? ShaderBlob.TryReadProgram(entry) : null;
							IReadOnlyList<string> keywords = indexedKeywords.Count > 0 ? indexedKeywords : parsed?.Keywords ?? [];
							sb.Append($"\n//////// pass {pass.State.Name_R} {stage}, blob {index}, keywords: {string.Join(" ", keywords)}\n");
							if (entry is not null)
							{
								sb.Append(parsed is not null ? parsed.CodeText : "// unreadable: " + ShaderBlob.FirstProgramHex).Append('\n');
							}
						}
					}
				}
			}
			Directory.CreateDirectory(Folder);
			File.WriteAllLines(Path.Combine(Folder, "_failures.txt"), GlslShaderTranslator.Failures.Select(f => $"{f.Key}: {f.Value}"));
			string name = string.Concat(shader.ParsedForm.Name.String.Select(c => char.IsLetterOrDigit(c) ? c : '_'));
			File.WriteAllText(Path.Combine(Folder, name + ".glsl"), sb.ToString());
		}
		catch (Exception e)
		{
			File.AppendAllText(Path.Combine(Folder, "_errors.txt"), $"{shader.ParsedForm.Name}: {e}\n");
		}
	}
}
