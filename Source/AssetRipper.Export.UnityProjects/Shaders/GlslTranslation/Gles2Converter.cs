using System.Text;
using System.Text.RegularExpressions;

namespace AssetRipper.Export.UnityProjects.Shaders.GlslTranslation;

/// <summary>
/// Rewrites an OpenGL ES 2 stage, as Unity's hlsl2glsl generated it before Unity 2019 (attribute, varying, gl_FragData, texture2D,
/// matrix arithmetic), into the OpenGL ES 3 form that <see cref="GlslToHlsl"/> reads.
/// </summary>
/// <remarks>
/// GLSL matrices are column-major: m[i] is a column and "m * v" transforms v. In the HLSL output every matrix is stored
/// transposed (HLSL row i = GLSL column i), so indexing and constructors keep their GLSL meaning, and "a * b" becomes mul(b, a).
/// Uniform matrices are bound by Unity untransposed: the code uses a transposed copy made at the start of main.
/// </remarks>
internal static partial class Gles2Converter
{
	public const string FragmentOutput = "glsl_FragOut0";
	private const string TransposedPrefix = "glsl_t_";

	/// <summary>
	/// True for hlsl2glsl output: GLSL ES 1.00 has attribute/varying and gl_FragData or gl_FragColor.
	/// </summary>
	public static bool IsGles2(string source)
	{
		return Regex.IsMatch(source, @"^\s*(attribute|varying)\s", RegexOptions.Multiline)
			|| source.Contains("gl_FragData", StringComparison.Ordinal)
			|| source.Contains("gl_FragColor", StringComparison.Ordinal);
	}

	public static string Convert(string source, bool vertex)
	{
		source = PrecisionRegex().Replace(source, "");
		source = Regex.Replace(source, @"^\s*attribute\s+", "in ", RegexOptions.Multiline);
		source = Regex.Replace(source, @"^\s*varying\s+", vertex ? "out " : "in ", RegexOptions.Multiline);
		if (!vertex)
		{
			if (Regex.IsMatch(source, @"gl_FragData\s*\[\s*[1-9]"))
			{
				throw new GlslToHlsl.TranslationException("multiple render targets");
			}
			source = Regex.Replace(source, @"gl_FragData\s*\[\s*0\s*\]", FragmentOutput);
			source = Regex.Replace(source, @"\bgl_FragColor\b", FragmentOutput);
			source = $"out vec4 {FragmentOutput};\n" + source;
		}
		if (Regex.IsMatch(source, @"\b(texture2DProj|texture2DProjLodEXT|shadow2DEXT|shadow2DProjEXT|texture2DGradEXT)\b"))
		{
			throw new GlslToHlsl.TranslationException("unsupported texture function");
		}
		source = Regex.Replace(source, @"\b(texture2DLodEXT|textureCubeLodEXT|texture2DLod|textureCubeLod)\s*\(", "textureLod(");
		source = Regex.Replace(source, @"\b(texture2D|textureCube)\s*\(", "texture(");

		Dictionary<string, string> types = CollectTypes(source);
		if (!types.Values.Any(IsMatrix) && !Regex.IsMatch(source, @"\bmat[234]\s*\("))
		{
			return source;
		}

		// Uniform matrices: transposed copies, made at the start of main
		List<string> uniformMatrices = UniformRegex().Matches(source)
			.Where(m => IsMatrix(m.Groups["type"].Value))
			.Select(m => m.Groups["name"].Value)
			.ToList();
		Match main = MainRegex().Match(source);
		if (!main.Success)
		{
			throw new GlslToHlsl.TranslationException("no main function");
		}
		int open = source.IndexOf('{', main.Index);
		string head = source[..(open + 1)];
		string rest = source[(open + 1)..];
		foreach (string name in uniformMatrices)
		{
			rest = Regex.Replace(rest, $@"(?<![\w.]){Regex.Escape(name)}\b", TransposedPrefix + name);
			types[TransposedPrefix + name] = types[name];
		}
		StringBuilder init = new();
		foreach (string name in uniformMatrices)
		{
			head = $"{types[name]} {TransposedPrefix}{name};\n" + head;
			init.Append($"\n  {TransposedPrefix}{name} = transpose({name});");
		}
		return RewriteMatrixProducts(head, types) + init + RewriteMatrixProducts(rest, types);
	}

	// ---------------------------------------------------------------- types

	[GeneratedRegex(@"\b(highp|mediump|lowp)\s+")]
	private static partial Regex PrecisionRegex();

	[GeneratedRegex(@"\buniform\s+(?<type>\w+)\s+(?<name>\w+)")]
	private static partial Regex UniformRegex();

	[GeneratedRegex(@"\bvoid\s+main\s*\(\s*\)")]
	private static partial Regex MainRegex();

	[GeneratedRegex(@"\b(?<type>float|int|bool|vec[234]|ivec[234]|bvec[234]|mat[234]|sampler2D|samplerCube)\s+(?<name>[A-Za-z_]\w*)\s*(?=[;=\[,)])")]
	private static partial Regex DeclarationRegex();

	private static Dictionary<string, string> CollectTypes(string source)
	{
		Dictionary<string, string> types = new(StringComparer.Ordinal);
		foreach (Match m in DeclarationRegex().Matches(source))
		{
			types[m.Groups["name"].Value] = m.Groups["type"].Value;
		}
		return types;
	}

	private static bool IsMatrix(string type) => type is "mat2" or "mat3" or "mat4";

	private static bool IsScalar(string type) => type is "float" or "int" or "bool";

	private static int Size(string type) => type.Length > 0 && char.IsDigit(type[^1]) ? type[^1] - '0' : 1;

	// ---------------------------------------------------------------- statements

	/// <summary>
	/// Rewrites the statements of a code block that involve matrices; others are kept as they are.
	/// </summary>
	private static string RewriteMatrixProducts(string code, Dictionary<string, string> types)
	{
		StringBuilder sb = new();
		int start = 0;
		int depth = 0;
		for (int i = 0; i < code.Length; i++)
		{
			char c = code[i];
			if (c == '(')
			{
				depth++;
			}
			else if (c == ')')
			{
				depth--;
			}
			else if (depth == 0 && c is ';' or '{' or '}')
			{
				sb.Append(RewriteStatement(code[start..i], types)).Append(c);
				start = i + 1;
			}
		}
		sb.Append(code[start..]);
		return sb.ToString();
	}

	private static string RewriteStatement(string statement, Dictionary<string, string> types)
	{
		List<string> tokens = Tokenize(statement);
		bool involvesMatrix = tokens.Any(t => types.TryGetValue(t, out string? type) && IsMatrix(type) || IsMatrix(t));
		if (!involvesMatrix || tokens.Count == 0 || !tokens.Contains("*") && !tokens.Contains("*="))
		{
			return statement;
		}
		if (tokens[0] is "if" or "for" or "while" or "return" or "else")
		{
			throw new GlslToHlsl.TranslationException("matrix product in control statement");
		}
		string prefix = "";
		int position = 0;
		if (tokens[0] == "const")
		{
			prefix = "const ";
			position = 1;
		}
		if (position + 1 < tokens.Count && IsTypeName(tokens[position]) && IsIdentifier(tokens[position + 1]))
		{
			prefix += tokens[position] + " ";
			position++;
		}
		Parser parser = new(tokens, position, types);
		Node node = parser.ParseAssignment();
		if (!parser.AtEnd)
		{
			throw new GlslToHlsl.TranslationException("unparsed matrix statement: " + statement.Trim());
		}
		string leading = statement[..(statement.Length - statement.TrimStart().Length)];
		return leading + prefix + node.Code;
	}

	private static bool IsTypeName(string token) => token is "float" or "int" or "bool" || Regex.IsMatch(token, @"^(vec|ivec|bvec|mat)[234]$");

	private static bool IsIdentifier(string token) => token.Length > 0 && (char.IsLetter(token[0]) || token[0] == '_');

	// ---------------------------------------------------------------- expressions

	[GeneratedRegex(@"\s*(?<token>\d+\.?\d*(?:[eE][-+]?\d+)?|\.\d+(?:[eE][-+]?\d+)?|[A-Za-z_]\w*|<=|>=|==|!=|&&|\|\||\+=|-=|\*=|/=|\+\+|--|[-+*/%<>=!?:.,()\[\]])")]
	private static partial Regex TokenRegex();

	private static List<string> Tokenize(string text)
	{
		List<string> tokens = [];
		int position = 0;
		while (position < text.Length)
		{
			if (char.IsWhiteSpace(text[position]))
			{
				position++;
				continue;
			}
			Match m = TokenRegex().Match(text, position);
			if (!m.Success || m.Index != position && text[position..m.Groups["token"].Index].Trim().Length > 0)
			{
				throw new GlslToHlsl.TranslationException("cannot read matrix statement: " + text.Trim());
			}
			tokens.Add(m.Groups["token"].Value);
			position = m.Index + m.Length;
		}
		return tokens;
	}

	private sealed record class Node(string Code, string Type);

	private sealed class Parser(List<string> tokens, int position, Dictionary<string, string> types)
	{
		private int position = position;

		public bool AtEnd => position >= tokens.Count;

		private string? Peek => position < tokens.Count ? tokens[position] : null;

		private string Next() => position < tokens.Count ? tokens[position++] : throw new GlslToHlsl.TranslationException("unexpected end of matrix statement");

		private void Expect(string token)
		{
			if (Next() != token)
			{
				throw new GlslToHlsl.TranslationException($"expected {token} in matrix statement");
			}
		}

		public Node ParseAssignment()
		{
			Node left = ParseTernary();
			if (Peek is "=" or "+=" or "-=" or "*=" or "/=")
			{
				string op = Next();
				Node right = ParseAssignment();
				if (op == "*=" && (IsMatrix(left.Type) || IsMatrix(right.Type)))
				{
					return new Node($"{left.Code} = {Multiply(left, right).Code}", left.Type);
				}
				return new Node($"{left.Code} {op} {right.Code}", left.Type);
			}
			return left;
		}

		private Node ParseTernary()
		{
			Node condition = ParseBinary(0);
			if (Peek == "?")
			{
				Next();
				Node a = ParseAssignment();
				Expect(":");
				Node b = ParseAssignment();
				return new Node($"({condition.Code} ? {a.Code} : {b.Code})", a.Type);
			}
			return condition;
		}

		private static readonly string[][] Levels =
		[
			["||"], ["&&"], ["==", "!="], ["<", ">", "<=", ">="], ["+", "-"], ["*", "/", "%"],
		];

		private Node ParseBinary(int level)
		{
			if (level == Levels.Length)
			{
				return ParseUnary();
			}
			Node left = ParseBinary(level + 1);
			while (Peek is string op && Levels[level].Contains(op))
			{
				Next();
				Node right = ParseBinary(level + 1);
				if (op == "*" && (IsMatrix(left.Type) || IsMatrix(right.Type)))
				{
					left = Multiply(left, right);
				}
				else
				{
					string type = level < 4 ? "bool" : IsScalar(left.Type) ? right.Type : left.Type;
					left = new Node($"({left.Code} {op} {right.Code})", type);
				}
			}
			return left;
		}

		/// <summary>
		/// GLSL "a * b" with a matrix operand: mul(b, a) on transposed storage.
		/// </summary>
		private static Node Multiply(Node left, Node right)
		{
			string type;
			if (IsMatrix(left.Type) && IsMatrix(right.Type))
			{
				type = left.Type;
			}
			else if (IsMatrix(left.Type))
			{
				type = IsScalar(right.Type) ? left.Type : "vec" + Size(left.Type);
			}
			else
			{
				type = IsScalar(left.Type) ? right.Type : "vec" + Size(right.Type);
			}
			return new Node($"mul({right.Code}, {left.Code})", type);
		}

		private Node ParseUnary()
		{
			if (Peek is "-" or "+" or "!")
			{
				string op = Next();
				Node operand = ParseUnary();
				return new Node($"{op}{operand.Code}", operand.Type);
			}
			return ParsePostfix(ParsePrimary());
		}

		private Node ParsePrimary()
		{
			string token = Next();
			if (token == "(")
			{
				Node inner = ParseAssignment();
				Expect(")");
				return new Node($"({inner.Code})", inner.Type);
			}
			if (char.IsDigit(token[0]) || token[0] == '.')
			{
				return new Node(token, token.Contains('.') || token.Contains('e') || token.Contains('E') ? "float" : "int");
			}
			if (token is "true" or "false")
			{
				return new Node(token, "bool");
			}
			if (!IsIdentifier(token))
			{
				throw new GlslToHlsl.TranslationException("unexpected token in matrix statement: " + token);
			}
			if (Peek == "(")
			{
				Next();
				List<Node> args = [];
				if (Peek != ")")
				{
					args.Add(ParseAssignment());
					while (Peek == ",")
					{
						Next();
						args.Add(ParseAssignment());
					}
				}
				Expect(")");
				return new Node($"{token}({string.Join(", ", args.Select(a => a.Code))})", CallType(token, args));
			}
			return new Node(token, types.TryGetValue(token, out string? type) ? type : "?");
		}

		private static string CallType(string name, List<Node> args)
		{
			if (IsTypeName(name))
			{
				return name;
			}
			return name switch
			{
				"dot" or "length" or "distance" => "float",
				"cross" => "vec3",
				"texture" or "textureLod" => "vec4",
				"any" or "all" => "bool",
				_ => args.Count > 0 ? args.MaxBy(a => IsScalar(a.Type) ? 0 : Size(a.Type))!.Type : "?",
			};
		}

		private Node ParsePostfix(Node node)
		{
			while (true)
			{
				if (Peek == ".")
				{
					Next();
					string field = Next();
					string type = field.Length == 1 ? "float" : "vec" + field.Length;
					node = new Node($"{node.Code}.{field}", type);
				}
				else if (Peek == "[")
				{
					Next();
					Node index = ParseAssignment();
					Expect("]");
					string type = IsMatrix(node.Type) ? "vec" + Size(node.Type) : node.Type.StartsWith("vec", StringComparison.Ordinal) ? "float" : node.Type;
					node = new Node($"{node.Code}[{index.Code}]", type);
				}
				else if (Peek is "++" or "--")
				{
					node = new Node(node.Code + Next(), node.Type);
				}
				else
				{
					return node;
				}
			}
		}
	}
}
