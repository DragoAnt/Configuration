using System.Text;

namespace DragoAnt.Configuration.Expressions.Parsing;

internal static class TemplateParser
{
    private const char DefaultPrefix = '~';
    private const string DirectivePrefixes = "!#$%&*+-./;<=>@^_~";
    private const int MaxDepth = 16;
    private const int MaxFormats = 8;

    public static bool NeedsParsing(string text) => text.Contains("~{", StringComparison.Ordinal);

    public static ParseResult Parse(string text) => new Scan(text).Run();

    private sealed class Scan(string text)
    {
        private int _index;
        private int _depth;
        private char _prefix = DefaultPrefix;
        private SyntaxError? _error;

        private bool AtEnd => _index >= text.Length;

        private char Current => AtEnd ? '\0' : text[_index];

        private bool AtOpening => Current == _prefix && At(_index + 1, '{');

        private bool AtEscape => AtOpening && At(_index + 2, '{');

        public ParseResult Run()
        {
            ReadDirective();

            var parts = new PartList();
            while (_error is null && !AtEnd)
            {
                if (AtOpening)
                    ReadOpening(parts);
                else
                    parts.Append(text[_index++]);
            }

            return new(_error is null ? parts.ToTemplate() : null, _prefix, _error);
        }

        private void ReadDirective()
        {
            if (!AtOpening || AtEscape)
                return;

            _index += 2;
            SkipSpaces();
            if (ReadWord() != Names.Directive || Current == ':')
            {
                _index = 0;
                return;
            }

            SkipSpaces();
            if (!Skip('('))
            {
                Unexpected(0, "'(' is expected after the directive name.");
                return;
            }

            SkipSpaces();
            var prefix = Current;
            if (!DirectivePrefixes.Contains(prefix))
            {
                Unexpected(0, "This character cannot be a prefix.");
                return;
            }

            _index++;
            SkipSpaces();
            if (!Skip(')'))
            {
                Unexpected(0, "')' is expected: a prefix is one character.");
                return;
            }

            SkipSpaces();
            if (!Skip('}'))
            {
                Unexpected(0, "'}' is expected after the directive.");
                return;
            }

            _prefix = prefix;
        }

        private void ReadOpening(PartList parts)
        {
            if (AtEscape)
            {
                parts.Append(_prefix);
                parts.Append('{');
                _index += 3;
            }
            else if (ReadExpression() is { } expression)
            {
                parts.Add(expression);
            }
        }

        private ExpressionPart? ReadExpression()
        {
            var start = _index;
            // The limit also keeps the recursion from overflowing the stack.
            if (_depth == MaxDepth)
                return Fail<ExpressionPart>(start, "Expressions are nested too deep.");

            _depth++;
            _index += 2;
            SkipSpaces();

            var nameStart = _index;
            if (ReadName(start) is not { } name)
                return null;
            if (name == Names.Directive)
                return Fail<ExpressionPart>(nameStart, "The prefix directive is allowed only at the first character.");

            SkipSpaces();
            IReadOnlyList<Argument> arguments = [];
            if (Skip('('))
            {
                if (ReadArguments(start) is not { } read)
                    return null;
                arguments = read;
                SkipSpaces();
            }

            Argument? fallback = null;
            if (AtFallback())
            {
                _index += 2;
                fallback = ReadArgument(start);
                if (fallback is null)
                    return null;
            }

            if (ReadFormats(start) is not { } formats)
                return null;

            if (!Skip('}'))
                return Unexpected<ExpressionPart>(start, "'}' is expected.");

            _depth--;
            return new(name, arguments, fallback, formats, start, _index - start);
        }

        private List<FormatName>? ReadFormats(int start)
        {
            List<FormatName> formats = [];
            while (Skip('|'))
            {
                SkipSpaces();
                var position = _index;
                if (ReadValidWord(start, "A format name is expected.") is not { } name)
                    return null;
                if (formats.Count == MaxFormats)
                    return Fail<List<FormatName>>(position, $"An expression can have at most {MaxFormats} formats.");
                formats.Add(new(name, position));
                SkipSpaces();
            }

            return formats;
        }

        private string? ReadName(int start)
        {
            var from = _index;
            if (ReadValidWord(start, "A name is expected.") is null)
                return null;
            if (Skip(':') && ReadValidWord(start, "A name is expected after ':'.") is null)
                return null;
            return text[from.._index];
        }

        private string? ReadValidWord(int start, string missing)
        {
            var from = _index;
            var word = ReadWord();
            if (word.Length == 0)
                return Unexpected<string>(start, missing);
            return Names.IsValid(word) ? word : Fail<string>(from, Names.Rule);
        }

        private List<Argument>? ReadArguments(int start)
        {
            List<Argument> arguments = [];
            SkipSpaces();
            if (Skip(')'))
                return arguments;

            while (true)
            {
                if (ReadArgument(start) is not { } argument)
                    return null;
                arguments.Add(argument);

                if (Skip(')'))
                    return arguments;
                if (!Skip(','))
                    return Unexpected<List<Argument>>(start, "',' or ')' is expected. Quote a value with special characters.");
            }
        }

        private Argument? ReadArgument(int start)
        {
            SkipSpaces();
            if (Current != '\'')
                return ReadBare(start);

            var quoted = ReadQuoted(start);
            SkipSpaces();
            return quoted;
        }

        private Argument? ReadBare(int start)
        {
            var parts = new PartList();
            while (_error is null && !AtEnd)
            {
                if (AtOpening)
                    ReadOpening(parts);
                else if (Current is ',' or '(' or ')' or '{' or '}' or '\'' or '|' || AtFallback())
                    break;
                else
                    parts.Append(text[_index++]);
            }

            if (_error is not null)
                return null;

            parts.TrimEnd();
            return parts.IsEmpty
                ? Unexpected<Argument>(start, "A value is expected. Write '' for an empty string.")
                : new(parts.ToTemplate(), IsQuoted: false);
        }

        private Argument? ReadQuoted(int start)
        {
            var parts = new PartList();
            _index++;
            while (!AtEnd)
            {
                if (AtEscape)
                {
                    ReadOpening(parts);
                }
                else if (AtOpening)
                {
                    return Fail<Argument>(_index, "An expression is not allowed inside quotes.");
                }
                else if (Current != '\'')
                {
                    parts.Append(text[_index++]);
                }
                else if (At(_index + 1, '\''))
                {
                    parts.Append('\'');
                    _index += 2;
                }
                else
                {
                    _index++;
                    return new(parts.ToTemplate(), IsQuoted: true);
                }
            }

            return Fail<Argument>(start, "The quote is not closed.");
        }

        private string ReadWord()
        {
            var from = _index;
            while (Names.IsWordCharacter(Current))
                _index++;
            return text[from.._index];
        }

        private void SkipSpaces()
        {
            while (Current == ' ')
                _index++;
        }

        private bool Skip(char expected)
        {
            if (Current != expected)
                return false;
            _index++;
            return true;
        }

        private bool At(int index, char expected) => index < text.Length && text[index] == expected;

        private bool AtFallback() => Current == '?' && At(_index + 1, '?');

        private void Unexpected(int start, string reason) => Unexpected<object>(start, reason);

        private T? Unexpected<T>(int start, string reason)
            where T : class =>
            AtEnd ? Fail<T>(start, "The expression is not closed.") : Fail<T>(_index, reason);

        private T? Fail<T>(int position, string reason)
            where T : class
        {
            _error = new(position, reason);
            return null;
        }
    }

    private sealed class PartList
    {
        private readonly List<TemplatePart> _parts = [];
        private readonly StringBuilder _literal = new();

        public bool IsEmpty => _parts.Count == 0 && _literal.Length == 0;

        public void Append(char value) => _literal.Append(value);

        public void Add(ExpressionPart expression)
        {
            AddLiteral();
            _parts.Add(expression);
        }

        public void TrimEnd()
        {
            while (_literal.Length > 0 && _literal[^1] == ' ')
                _literal.Length--;
        }

        public Template ToTemplate()
        {
            AddLiteral();
            if (_parts.Count == 0)
                _parts.Add(new LiteralPart(""));
            return new(_parts);
        }

        private void AddLiteral()
        {
            if (_literal.Length == 0)
                return;
            _parts.Add(new LiteralPart(_literal.ToString()));
            _literal.Clear();
        }
    }
}

internal readonly record struct ParseResult(Template? Template, char Prefix, SyntaxError? Error);

internal sealed record SyntaxError(int Position, string Reason);
