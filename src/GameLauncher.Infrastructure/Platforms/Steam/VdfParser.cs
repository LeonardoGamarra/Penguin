using System.Text;

namespace GameLauncher.Infrastructure.Platforms.Steam;

/// <summary>
/// Parser mínimo para o formato VDF/KeyValues da Valve. Suporta apenas o
/// que os arquivos da Steam realmente usam: pares "chave" "valor" e
/// blocos aninhados "chave" { ... }. Comentários (//) são ignorados.
/// </summary>
public static class VdfParser
{
    public static VdfNode Parse(string content)
    {
        var position = 0;
        var root = new VdfNode();
        ParseChildren(content, ref position, root);
        return root;
    }

    private static void ParseChildren(string text, ref int pos, VdfNode parent)
    {
        while (true)
        {
            SkipWhitespaceAndComments(text, ref pos);

            if (pos >= text.Length || text[pos] == '}')
            {
                if (pos < text.Length) pos++; // consome '}'
                return;
            }

            var key = ReadQuotedString(text, ref pos);
            SkipWhitespaceAndComments(text, ref pos);

            if (pos >= text.Length) return;

            if (text[pos] == '{')
            {
                pos++; // consome '{'
                var child = new VdfNode();
                ParseChildren(text, ref pos, child);
                parent.Children[key] = child;
            }
            else
            {
                var value = ReadQuotedString(text, ref pos);
                parent.Children[key] = new VdfNode { Value = value };
            }
        }
    }

    private static string ReadQuotedString(string text, ref int pos)
    {
        SkipWhitespaceAndComments(text, ref pos);
        if (pos >= text.Length || text[pos] != '"')
            return string.Empty;

        pos++; // abre aspas
        var sb = new StringBuilder();
        while (pos < text.Length && text[pos] != '"')
        {
            if (text[pos] == '\\' && pos + 1 < text.Length)
            {
                sb.Append(text[pos + 1]);
                pos += 2;
                continue;
            }
            sb.Append(text[pos]);
            pos++;
        }
        pos++; // fecha aspas
        return sb.ToString();
    }

    private static void SkipWhitespaceAndComments(string text, ref int pos)
    {
        while (pos < text.Length)
        {
            if (char.IsWhiteSpace(text[pos]))
            {
                pos++;
            }
            else if (pos + 1 < text.Length && text[pos] == '/' && text[pos + 1] == '/')
            {
                while (pos < text.Length && text[pos] != '\n') pos++;
            }
            else
            {
                break;
            }
        }
    }
}
