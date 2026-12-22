using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Crater.Util;

public sealed class TomlTable : Dictionary<string, object>
{
	public string? String(string key) => TryGetValue(key, out object? value) ? value as string : null;

	public bool? Bool(string key) => TryGetValue(key, out object? value) && value is bool flag ? flag : null;

	public List<string> Strings(string key)
	{
		if (TryGetValue(key, out object? value) && value is List<object> list)
		{
			return list.OfType<string>().ToList();
		}

		return [];
	}

	public TomlTable? Table(string key) => TryGetValue(key, out object? value) ? value as TomlTable : null;
}

public static partial class TomlText
{
	[GeneratedRegex(@"^[A-Za-z0-9_\-]+$")]
	private static partial Regex BareKeyRegex();

	public static string Key(string key) => BareKeyRegex().IsMatch(key) ? key : Quote(key);

	public static string Quote(string text) => $"\"{text.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";
}

public static class Toml
{
	static readonly Dictionary<char, char> Escapes = new()
	{
		['b'] = '\b',
		['t'] = '\t',
		['n'] = '\n',
		['f'] = '\f',
		['r'] = '\r',
	};

	static readonly Dictionary<char, int> UnicodeEscapes = new() { ['u'] = 4, ['U'] = 8 };

	public static TomlTable Parse(string text, string source, bool strict = false)
	{
		TomlTable root = new();
		TomlTable current = root;
		string[] lines = text.Replace("\r", "").Split('\n');
		int lineNumber = 0;

		while (lineNumber < lines.Length)
		{
			int startLine = ++lineNumber;
			string line = StripComment(lines[startLine - 1]).Trim();

			if (line.Length == 0)
			{
				continue;
			}

			while (!line.StartsWith('[') && OpenBrackets(line) > 0 && lineNumber < lines.Length)
			{
				line += " " + StripComment(lines[lineNumber++]).Trim();
			}

			try
			{
				if (line.StartsWith('['))
				{
					if (strict && (line.StartsWith("[[") || !line.EndsWith(']')))
					{
						throw new FormatException("expected a [table]");
					}

					current = OpenSection(root, line);
					continue;
				}

				int equals = FindEquals(line);

				if (equals < 0)
				{
					throw new FormatException("expected key = value");
				}

				string key = line[..equals].Trim();
				int position = equals + 1;
				object value = ParseValue(line, ref position, strict);

				if (strict)
				{
					SetStrict(current, key, value, line[position..]);
					continue;
				}

				current[UnquoteKey(key)] = value;
			}
			catch (FormatException exception)
			{
				throw new CraterException($"{Fmt.File(source)} line {startLine}: {exception.Message}");
			}
		}

		return root;
	}

	static void SetStrict(TomlTable table, string path, object value, string rest)
	{
		if (rest.Trim().Length > 0)
		{
			throw new FormatException($"unexpected {Fmt.Val(rest.Trim())} after the value");
		}

		List<string> parts = SplitKey(path).Select(part => UnquoteKey(part.Trim())).ToList();

		foreach (string part in parts[..^1])
		{
			if (!table.TryGetValue(part, out object? child))
			{
				child = new TomlTable();
				table[part] = child;
			}

			table = child as TomlTable ?? throw new FormatException($"{Fmt.Val(part)} is not a table");
		}

		if (!table.TryAdd(parts[^1], value))
		{
			throw new FormatException($"{Fmt.Val(parts[^1])} is set twice");
		}
	}

	static TomlTable OpenSection(TomlTable root, string line)
	{
		string name = line.Trim('[', ']').Trim();
		TomlTable table = root;

		foreach (string part in SplitKey(name))
		{
			string key = UnquoteKey(part.Trim());

			if (table.Table(key) is not TomlTable child)
			{
				child = new TomlTable();
				table[key] = child;
			}

			table = child;
		}

		return table;
	}

	static List<string> SplitKey(string name)
	{
		List<string> parts = [];
		StringBuilder current = new();
		char? quote = null;

		foreach (char character in name)
		{
			if (quote is null && character is '"' or '\'')
			{
				quote = character;
			}
			else if (quote == character)
			{
				quote = null;
			}
			else if (quote is null && character == '.')
			{
				parts.Add(current.ToString());
				current.Clear();
				continue;
			}

			current.Append(character);
		}

		parts.Add(current.ToString());

		return parts;
	}

	static object ParseValue(string text, ref int position, bool strict)
	{
		SkipSpaces(text, ref position);

		if (position >= text.Length)
		{
			throw new FormatException("missing value");
		}

		char first = text[position];

		if (first is '"' or '\'')
		{
			return ParseString(text, ref position);
		}

		if (first == '[')
		{
			return ParseArray(text, ref position, strict);
		}

		if (first == '{')
		{
			return ParseInlineTable(text, ref position, strict);
		}

		int start = position;

		while (position < text.Length && text[position] is not (',' or ']' or '}'))
		{
			position++;
		}

		string bare = text[start..position].Trim();

		return bare switch
		{
			"true" => true,
			"false" => false,
			_ when strict => ParseNumber(bare),
			_ => bare,
		};
	}

	static object ParseNumber(string bare)
	{
		string digits = bare.Replace("_", "");

		if (long.TryParse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long whole))
		{
			return whole;
		}

		return double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
			? number
			: throw new FormatException($"put {Fmt.Val(bare)} in quotes");
	}

	static string ParseString(string text, ref int position)
	{
		char quote = text[position];
		StringBuilder builder = new();

		position++;

		while (position < text.Length && text[position] != quote)
		{
			if (quote == '"' && text[position] == '\\' && position + 1 < text.Length)
			{
				position++;
				AppendEscape(builder, text, ref position);
			}
			else
			{
				builder.Append(text[position]);
			}

			position++;
		}

		if (position >= text.Length)
		{
			throw new FormatException("unterminated string");
		}

		position++;

		return builder.ToString();
	}

	static void AppendEscape(StringBuilder builder, string text, ref int position)
	{
		char escape = text[position];

		if (!UnicodeEscapes.TryGetValue(escape, out int length))
		{
			builder.Append(Escapes.GetValueOrDefault(escape, escape));
			return;
		}

		int start = position + 1;
		bool complete = start + length <= text.Length;

		if (!complete || !int.TryParse(text.AsSpan(start, length), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code) || !Rune.IsValid(code))
		{
			throw new FormatException($"\\{escape} needs {length} hexadecimal digits of a character");
		}

		builder.Append(new Rune(code).ToString());
		position += length;
	}

	static List<object> ParseArray(string text, ref int position, bool strict)
	{
		List<object> items = [];

		position++;

		while (true)
		{
			SkipSpaces(text, ref position);

			if (position >= text.Length)
			{
				throw new FormatException("unterminated array");
			}

			if (text[position] == ']')
			{
				position++;
				return items;
			}

			items.Add(ParseValue(text, ref position, strict));
			SkipSpaces(text, ref position);

			if (position < text.Length && text[position] == ',')
			{
				position++;
			}
		}
	}

	static TomlTable ParseInlineTable(string text, ref int position, bool strict)
	{
		TomlTable table = new();

		position++;

		while (true)
		{
			SkipSpaces(text, ref position);

			if (position >= text.Length)
			{
				throw new FormatException("unterminated inline table");
			}

			if (text[position] == '}')
			{
				position++;
				return table;
			}

			int equals = text.IndexOf('=', position);

			if (equals < 0)
			{
				throw new FormatException("expected key = value in inline table");
			}

			string key = UnquoteKey(text[position..equals].Trim());

			position = equals + 1;
			table[key] = ParseValue(text, ref position, strict);

			SkipSpaces(text, ref position);

			if (position < text.Length && text[position] == ',')
			{
				position++;
			}
		}
	}

	static int OpenBrackets(string line)
	{
		int depth = 0;
		char? quote = null;

		for (int i = 0; i < line.Length; i++)
		{
			char current = line[i];

			if (quote is not null)
			{
				if (current == '\\' && quote == '"')
				{
					i++;
				}
				else if (current == quote)
				{
					quote = null;
				}
			}
			else if (current is '"' or '\'')
			{
				quote = current;
			}
			else if (current is '[' or '{')
			{
				depth++;
			}
			else if (current is ']' or '}')
			{
				depth--;
			}
		}

		return depth;
	}

	static void SkipSpaces(string text, ref int position)
	{
		while (position < text.Length && char.IsWhiteSpace(text[position]))
		{
			position++;
		}
	}

	static int FindEquals(string line)
	{
		char? quote = null;

		for (int i = 0; i < line.Length; i++)
		{
			if (quote is null && line[i] is '"' or '\'')
			{
				quote = line[i];
			}
			else if (quote == line[i])
			{
				quote = null;
			}
			else if (line[i] == '=' && quote is null)
			{
				return i;
			}
		}

		return -1;
	}

	static string StripComment(string line)
	{
		char? quote = null;

		for (int i = 0; i < line.Length; i++)
		{
			char current = line[i];

			if (quote == '"' && current == '\\')
			{
				i++;
			}
			else if (quote is null && current is '"' or '\'')
			{
				quote = current;
			}
			else if (quote == current)
			{
				quote = null;
			}
			else if (quote is null && current == '#')
			{
				return line[..i];
			}
		}

		return line;
	}

	static string UnquoteKey(string key)
	{
		bool quoted = key.Length >= 2 && key[0] is '"' or '\'' && key[^1] == key[0];

		return quoted ? key[1..^1] : key;
	}
}
