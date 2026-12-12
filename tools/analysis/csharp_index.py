"""A small, comment- and string-aware C# index for analysis tools.

The repository's authoritative C# model is Roslyn in ``tools/namecheck``.
This module exists because the inventory must also run where the .NET SDK is
not installed. It reads declarations structurally (balanced braces, token
streams) rather than with line regular expressions, and it is deliberately
narrow: classes, their base lists, public method signatures, and the token
range of each method body. It is enough to find MethodCaller call sites and
to match serialized component/method pairs against the game code; it is not
a compiler, and unresolved expressions are reported as unknown.
"""

import os
import re
from dataclasses import dataclass, field
from typing import Dict, Iterable, Iterator, List, Optional, Sequence, Tuple

ALIASES = {
    "bool": "System.Boolean",
    "byte": "System.Byte",
    "sbyte": "System.SByte",
    "char": "System.Char",
    "decimal": "System.Decimal",
    "double": "System.Double",
    "float": "System.Single",
    "int": "System.Int32",
    "uint": "System.UInt32",
    "long": "System.Int64",
    "ulong": "System.UInt64",
    "short": "System.Int16",
    "ushort": "System.UInt16",
    "object": "System.Object",
    "string": "System.String",
    "void": "System.Void",
}

MODIFIERS = {
    "public",
    "private",
    "protected",
    "internal",
    "static",
    "virtual",
    "override",
    "abstract",
    "sealed",
    "new",
    "partial",
    "extern",
    "unsafe",
    "async",
    "readonly",
}

MULTI_PUNCT = (
    "=>",
    "==",
    "!=",
    "<=",
    ">=",
    "&&",
    "||",
    "??",
    "?.",
    "::",
    "++",
    "--",
    "+=",
    "-=",
    "*=",
    "/=",
    "%=",
    "&=",
    "|=",
    "^=",
    "<<",
    ">>",
    "->",
    "..",
)


class ParseError(ValueError):
    pass


@dataclass
class Token:
    text: str
    kind: str
    line: int
    start: int
    end: int


@dataclass
class Tokenized:
    path: str
    source: str
    tokens: List[Token]
    match: Dict[int, int] = field(default_factory=dict)

    def original(self, first: int, last: int) -> str:
        """The original source text between two token indices, one line."""
        if first < 0 or last < first or last >= len(self.tokens):
            return ""
        text = self.source[self.tokens[first].start : self.tokens[last].end]
        return " ".join(text.split())

    def skip_attributes(self, index: int, end: int) -> int:
        while index < end and self.tokens[index].text == "[":
            close = self.match.get(index)
            if close is None or close >= end:
                return index
            index = close + 1
        return index


@dataclass
class Parameter:
    display: str
    canonical: str
    name: str = ""


@dataclass
class Method:
    name: str
    parameters: List[Parameter]
    public: bool
    static: bool
    line: int
    body_start: int
    body_end: int
    owner: str = ""


@dataclass
class TypeDeclaration:
    simple: str
    full: str
    kind: str
    path: str
    line: int
    base_names: List[str] = field(default_factory=list)
    body_start: int = 0
    body_end: int = 0
    parent: Optional[str] = None
    namespace: str = ""
    partial: bool = False
    methods: List[Method] = field(default_factory=list)


def tokenize(source: str, path: str = "<text>") -> Tokenized:
    if source.startswith("\ufeff"):
        source = source[1:]
    tokens: List[Token] = []
    i = 0
    line = 1
    length = len(source)
    at_line_start = True

    while i < length:
        char = source[i]
        if char == "\n":
            line += 1
            i += 1
            at_line_start = True
            continue
        if char in " \t\r":
            i += 1
            continue
        if char == "#" and at_line_start:
            while i < length and source[i] != "\n":
                i += 1
            continue
        at_line_start = False
        if char == "/" and i + 1 < length and source[i + 1] == "/":
            while i < length and source[i] != "\n":
                i += 1
            continue
        if char == "/" and i + 1 < length and source[i + 1] == "*":
            i += 2
            while i + 1 < length and not (source[i] == "*" and source[i + 1] == "/"):
                if source[i] == "\n":
                    line += 1
                i += 1
            i = min(length, i + 2)
            continue

        start = i
        if char == "@" and i + 1 < length and source[i + 1] == '"':
            i = _skip_verbatim(source, i + 1)
            tokens.append(Token(source[start:i], "string", line, start, i))
            continue
        if char == "$" and i + 1 < length and source[i + 1] in ('"', "@"):
            i = _skip_interpolated(source, i)
            tokens.append(Token(source[start:i], "string", line, start, i))
            line += source[start:i].count("\n")
            continue
        if char == '"':
            i = _skip_quoted(source, i, '"')
            tokens.append(Token(source[start:i], "string", line, start, i))
            line += source[start:i].count("\n")
            continue
        if char == "'":
            i = _skip_quoted(source, i, "'")
            tokens.append(Token(source[start:i], "char", line, start, i))
            continue
        if char.isalpha() or char == "_" or (char == "@" and i + 1 < length and (source[i + 1].isalpha() or source[i + 1] == "_")):
            if char == "@":
                i += 1
            while i < length and (source[i].isalnum() or source[i] == "_"):
                i += 1
            tokens.append(Token(source[start:i].lstrip("@"), "id", line, start, i))
            continue
        if char.isdigit():
            i += 1
            while i < length and (source[i].isalnum() or source[i] in "._"):
                i += 1
            tokens.append(Token(source[start:i], "number", line, start, i))
            continue
        matched = False
        for punct in MULTI_PUNCT:
            if source.startswith(punct, i):
                tokens.append(Token(punct, "punct", line, start, i + len(punct)))
                i += len(punct)
                matched = True
                break
        if matched:
            continue
        tokens.append(Token(char, "punct", line, start, i + 1))
        i += 1

    result = Tokenized(path, source, tokens)
    result.match = _match_delimiters(tokens)
    return result


def _skip_quoted(source: str, i: int, quote: str) -> int:
    i += 1
    while i < len(source):
        if source[i] == "\\":
            i += 2
            continue
        if source[i] == quote:
            return i + 1
        i += 1
    return len(source)


def _skip_verbatim(source: str, i: int) -> int:
    i += 1
    while i < len(source):
        if source[i] == '"':
            if i + 1 < len(source) and source[i + 1] == '"':
                i += 2
                continue
            return i + 1
        i += 1
    return len(source)


def _skip_interpolated(source: str, i: int) -> int:
    """Skip a $"..." or $@"..." literal, including its interpolation holes."""
    i += 1
    verbatim = False
    if i < len(source) and source[i] == "@":
        verbatim = True
        i += 1
    if i >= len(source) or source[i] != '"':
        return i
    i += 1
    depth = 0
    while i < len(source):
        char = source[i]
        if depth == 0:
            if verbatim and char == '"' and i + 1 < len(source) and source[i + 1] == '"':
                i += 2
                continue
            if char == '"':
                return i + 1
            if char == "{" and i + 1 < len(source) and source[i + 1] == "{":
                i += 2
                continue
            if char == "{" and not verbatim:
                depth = 1
                i += 1
                continue
            if not verbatim and char == "\\":
                i += 2
                continue
            i += 1
            continue
        if char == "{":
            depth += 1
        elif char == "}":
            depth -= 1
        elif char == '"':
            i = _skip_quoted(source, i, '"')
            continue
        i += 1
    return len(source)


def _match_delimiters(tokens: Sequence[Token]) -> Dict[int, int]:
    stack: List[int] = []
    pairs = {"(": ")", "[": "]", "{": "}"}
    closing = {value: key for key, value in pairs.items()}
    match: Dict[int, int] = {}
    for index, token in enumerate(tokens):
        if token.text in pairs:
            stack.append(index)
        elif token.text in closing:
            if not stack:
                continue
            open_index = stack[-1]
            if pairs[tokens[open_index].text] != token.text:
                # Recover by dropping unmatched opens; C# in this repository
                # is well formed, so this only guards against preprocessor
                # fragments that do not tokenize as one unit.
                continue
            stack.pop()
            match[open_index] = index
            match[index] = open_index
    return match


def _split_commas(tokens: Sequence[Token], first: int, last: int, match: Dict[int, int]) -> List[List[Token]]:
    parts: List[List[Token]] = []
    start = first
    i = first
    while i <= last:
        token = tokens[i]
        if token.text in ("(", "[", "{", "<"):
            close = match.get(i)
            if token.text == "<":
                close = _match_angle(tokens, i)
            if close is not None and close <= last:
                i = close + 1
                continue
        if token.text == ",":
            parts.append(list(tokens[start:i]))
            start = i + 1
        i += 1
    parts.append(list(tokens[start : last + 1]))
    return parts


def _match_angle(tokens: Sequence[Token], index: int) -> Optional[int]:
    depth = 0
    for i in range(index, len(tokens)):
        token = tokens[i].text
        if token == "<":
            depth += 1
        elif token == ">":
            depth -= 1
            if depth == 0:
                return i
        elif token in (";", "{", "}"):
            return None
    return None


def _tokens_text(tokens: Sequence[Token]) -> str:
    if not tokens:
        return ""
    out = [tokens[0].text]
    for previous, token in zip(tokens, tokens[1:]):
        if token.text in ("(", "[", ")", "]", ">", ",", ".", "::"):
            out.append(token.text)
        elif previous.text in ("(", "[", "<", ".", "::", ","):
            out.append(token.text)
        elif token.text == "<":
            out.append(token.text)
        else:
            out.append(" " + token.text)
    return "".join(out)


def canonical_type(display: str) -> str:
    text = display.strip()
    text = text.replace("global::", "").replace("+", ".").replace(" ", "")
    text = re.sub(r"\b([A-Za-z_][A-Za-z0-9_]*)\?", r"System.Nullable<\1>", text)
    for alias, full in ALIASES.items():
        text = re.sub(rf"(?<![A-Za-z0-9_.]){re.escape(alias)}(?![A-Za-z0-9_.])", full, text)
    return text


def normalize_parameters(tokens: Sequence[Token]) -> List[Parameter]:
    params: List[Parameter] = []
    if not tokens:
        return params
    for part in _split_parameter_parts(tokens):
        clean = [token for token in part if token.text not in ("ref", "out", "in", "params", "this", "scoped", "readonly")]
        while clean and clean[0].text == "[":
            depth = 0
            for index, token in enumerate(clean):
                if token.text == "[":
                    depth += 1
                elif token.text == "]":
                    depth -= 1
                    if depth == 0:
                        clean = clean[index + 1 :]
                        break
            else:
                clean = []
        if not clean:
            continue
        equals = next((index for index, token in enumerate(clean) if token.text == "="), len(clean))
        clean = clean[:equals]
        name = ""
        if len(clean) >= 2 and clean[-1].kind == "id":
            type_tokens = clean[:-1]
            name = clean[-1].text
        else:
            type_tokens = clean
        display = _tokens_text(type_tokens).strip()
        if display:
            params.append(Parameter(display, canonical_type(display), name))
    return params


def _split_parameter_parts(tokens: Sequence[Token]) -> List[List[Token]]:
    parts: List[List[Token]] = []
    start = 0
    depth = 0
    for index, token in enumerate(tokens):
        if token.text in ("<", "(", "["):
            depth += 1
        elif token.text in (">", ")", "]"):
            depth = max(0, depth - 1)
        elif token.text == "," and depth == 0:
            parts.append(list(tokens[start:index]))
            start = index + 1
    parts.append(list(tokens[start:]))
    return [part for part in parts if part]


def _statement_has(tokens: Sequence[Token], values: Iterable[str]) -> bool:
    wanted = set(values)
    return any(token.text in wanted for token in tokens)


def _modifiers_before(tokens: Sequence[Token], index: int) -> set:
    """The identifiers on the declaration line before token index.

    Scanning stops at the end of the previous declaration or at a closing
    attribute bracket, so a `partial` keyword belongs to the type that
    follows it, not to one declared earlier.
    """
    modifiers = set()
    i = index - 1
    while i >= 0 and tokens[i].text not in (";", "{", "}", "]", "["):
        if tokens[i].kind == "id":
            modifiers.add(tokens[i].text)
        i -= 1
    return modifiers


class CodeIndex:
    """Types, base lists, public methods and token ranges for game scripts."""

    def __init__(self, root: str, files: Iterable[str], methods: bool = True):
        self.root = root
        self.files: List[str] = sorted(files)
        self.sources: Dict[str, Tokenized] = {}
        self.types: List[TypeDeclaration] = []
        self.by_full: Dict[str, TypeDeclaration] = {}
        self.by_simple: Dict[str, List[TypeDeclaration]] = {}
        self.by_file: Dict[str, List[TypeDeclaration]] = {}
        for path in self.files:
            try:
                with open(os.path.join(root, path), encoding="utf-8", errors="replace") as handle:
                    source = handle.read()
            except OSError:
                continue
            tokenized = tokenize(source, path)
            self.sources[path] = tokenized
            self._collect_types(path, tokenized)
        self._resolve_parents()
        if methods:
            for declaration in self.types:
                declaration.methods = self._collect_methods(declaration)
        for declaration in self.types:
            self.by_full.setdefault(declaration.full, declaration)
            self.by_simple.setdefault(declaration.simple, []).append(declaration)
            self.by_file.setdefault(declaration.path, []).append(declaration)

    # -- declarations ---------------------------------------------------

    def _collect_types(self, path: str, tokenized: Tokenized) -> None:
        tokens = tokenized.tokens
        namespaces: List[Tuple[str, int, int]] = []
        index = 0
        while index < len(tokens):
            token = tokens[index]
            if token.text == "namespace":
                start = index
                parts: List[str] = []
                i = index + 1
                while i < len(tokens) and tokens[i].text not in ("{", ";"):
                    parts.append(tokens[i].text)
                    i += 1
                if i < len(tokens) and tokens[i].text == "{":
                    close = tokenized.match.get(i)
                    if close is not None:
                        namespaces.append(("".join(parts), i, close))
                        index = i + 1
                        continue
                index = i + 1
                continue
            if token.text in ("class", "struct", "interface", "enum", "record"):
                if index + 1 >= len(tokens) or tokens[index + 1].kind != "id":
                    index += 1
                    continue
                kind = token.text
                name_index = index + 1
                if kind == "record" and tokens[name_index].text in ("class", "struct"):
                    name_index += 1
                if name_index >= len(tokens) or tokens[name_index].kind != "id":
                    index += 1
                    continue
                name = tokens[name_index].text
                i = name_index + 1
                if i < len(tokens) and tokens[i].text == "<":
                    close_angle = _match_angle(tokens, i)
                    if close_angle is not None:
                        i = close_angle + 1
                base_names: List[str] = []
                if i < len(tokens) and tokens[i].text == ":":
                    base_tokens: List[Token] = []
                    i += 1
                    depth = 0
                    while i < len(tokens):
                        current = tokens[i].text
                        if current in ("<", "(", "["):
                            depth += 1
                        elif current in (">", ")", "]"):
                            depth = max(0, depth - 1)
                        elif depth == 0 and current in ("{", "where", ";"):
                            break
                        base_tokens.append(tokens[i])
                        i += 1
                    for part in _split_parameter_parts(base_tokens):
                        text = _tokens_text(part).strip()
                        if text:
                            base_names.append(text)
                while i < len(tokens) and tokens[i].text not in ("{", ";"):
                    i += 1
                if i >= len(tokens) or tokens[i].text != "{":
                    index = i + 1 if i < len(tokens) else i
                    continue
                close = tokenized.match.get(i)
                if close is None:
                    index = i + 1
                    continue
                namespace = self._namespace_at(namespaces, index)
                declaration = TypeDeclaration(
                    simple=name,
                    full=name,
                    kind=kind,
                    path=path,
                    line=token.line,
                    base_names=base_names,
                    body_start=i,
                    body_end=close,
                    namespace=namespace,
                    partial="partial" in _modifiers_before(tokens, index),
                )
                self.types.append(declaration)
                index = i + 1
                continue
            index += 1

    def _namespace_at(self, namespaces: Sequence[Tuple[str, int, int]], index: int) -> str:
        best = ""
        best_span = None
        for name, start, end in namespaces:
            if start < index < end:
                span = end - start
                if best_span is None or span < best_span:
                    best = name
                    best_span = span
        return best

    def _resolve_parents(self) -> None:
        parents: Dict[int, Optional[TypeDeclaration]] = {}
        for declaration in self.types:
            best: Optional[TypeDeclaration] = None
            for candidate in self.types:
                if candidate is declaration or candidate.kind == "enum" or candidate.path != declaration.path:
                    continue
                if candidate.body_start < declaration.body_start and declaration.body_end < candidate.body_end:
                    if best is None or (candidate.body_end - candidate.body_start) < (best.body_end - best.body_start):
                        best = candidate
            parents[id(declaration)] = best

        memo: Dict[int, str] = {}

        def full_name(declaration: TypeDeclaration) -> str:
            key = id(declaration)
            if key in memo:
                return memo[key]
            parent = parents.get(key)
            if parent is not None:
                result = full_name(parent) + "." + declaration.simple
            elif declaration.namespace:
                result = declaration.namespace + "." + declaration.simple
            else:
                result = declaration.simple
            memo[key] = result
            return result

        for declaration in self.types:
            declaration.full = full_name(declaration)
            parent = parents.get(id(declaration))
            declaration.parent = parent.full if parent is not None else None

    def partial_groups(self) -> Dict[str, List[str]]:
        """Each file whose type is split across files, with its group's files.

        Files that share any partial type are one group (a file with parts of
        two types joins both groups), as in the name checker's PartialGroups.
        Only groups with more than one file are returned.
        """
        parent: Dict[str, str] = {}

        def find(file: str) -> str:
            while parent[file] != file:
                parent[file] = parent[parent[file]]
                file = parent[file]
            return file

        owners: Dict[str, str] = {}
        for declaration in self.types:
            if not declaration.partial:
                continue
            parent.setdefault(declaration.path, declaration.path)
            owner = owners.setdefault(declaration.full, declaration.path)
            if owner != declaration.path:
                parent[find(owner)] = find(declaration.path)

        groups: Dict[str, List[str]] = {}
        for file in parent:
            groups.setdefault(find(file), []).append(file)
        return {
            file: sorted(members)
            for members in groups.values()
            if len(members) > 1
            for file in members
        }

    def _collect_methods(self, declaration: TypeDeclaration) -> List[Method]:
        tokenized = self.sources.get(declaration.path)
        if tokenized is None:
            return []
        tokens = tokenized.tokens
        methods: List[Method] = []
        i = declaration.body_start + 1
        end = declaration.body_end
        statement_start = i
        has_equals = False

        while i < end:
            token = tokens[i]
            if token.text == "[":
                close = tokenized.match.get(i)
                i = close + 1 if close is not None and close < end else i + 1
                continue
            if token.text in ("{", "}"):
                close = tokenized.match.get(i)
                if close is not None and close <= end:
                    i = close + 1
                else:
                    i += 1
                statement_start = i
                has_equals = False
                continue
            if token.text == ";":
                i += 1
                statement_start = i
                has_equals = False
                continue
            if token.text == "=":
                has_equals = True
                i += 1
                continue
            if token.text == "(":
                close = tokenized.match.get(i)
                if close is None or close >= end:
                    i += 1
                    continue
                method = self._parse_method(declaration, tokenized, statement_start, i, close)
                if method is not None:
                    methods.append(method)
                    body_end = method.body_end
                    i = body_end + 1
                    statement_start = i
                    has_equals = False
                    continue
                i = close + 1
                continue
            i += 1
        return methods

    def _parse_method(
        self, declaration: TypeDeclaration, tokenized: Tokenized, start: int, open: int, close: int
    ) -> Optional[Method]:
        tokens = tokenized.tokens
        start = tokenized.skip_attributes(start, open)
        prefix = [token for token in tokens[start:open] if token.text not in ("[", "]")]
        if not prefix:
            return None
        if _statement_has(prefix, ("delegate", "operator", "=>", "=")):
            return None
        name_index = open - 1
        if tokens[name_index].text == ">":
            depth = 0
            for index in range(name_index, start - 1, -1):
                if tokens[index].text == ">":
                    depth += 1
                elif tokens[index].text == "<":
                    depth -= 1
                    if depth == 0:
                        name_index = index - 1
                        break
        if name_index < start or tokens[name_index].kind != "id":
            return None
        name = tokens[name_index].text
        if name in ("if", "for", "foreach", "while", "switch", "catch", "using", "lock", "fixed", "return", "new", "typeof", "sizeof", "nameof", "checked", "unchecked", "base", "this"):
            return None
        before = tokens[start:name_index]
        modifiers = {token.text for token in before if token.text in MODIFIERS}
        return_tokens = [token for token in before if token.text not in MODIFIERS]
        if not return_tokens:
            # Constructor: MethodCaller never invokes constructors.
            return None
        params = normalize_parameters(tokens[open + 1 : close])
        after = close + 1
        while after < len(tokens) and tokens[after].text not in ("{", "=>", ";"):
            if tokens[after].text == "where":
                after += 1
                continue
            after += 1
        if after >= len(tokens):
            return None
        if tokens[after].text == "{":
            body_open = after
            body_close = tokenized.match.get(body_open)
            if body_close is None:
                return None
        elif tokens[after].text == "=>":
            body_open = after
            body_close = after
            depth = 0
            index = after
            while index < len(tokens):
                if tokens[index].text in ("(", "[", "{"):
                    depth += 1
                elif tokens[index].text in (")", "]", "}"):
                    depth = max(0, depth - 1)
                elif tokens[index].text == ";" and depth == 0:
                    body_close = index
                    break
                index += 1
        else:
            body_open = after
            body_close = after
        return Method(
            name=name,
            parameters=params,
            public="public" in modifiers,
            static="static" in modifiers,
            line=tokens[open].line,
            body_start=body_open,
            body_end=body_close,
            owner=declaration.full,
        )

    # -- queries --------------------------------------------------------

    def primary_type(self, path: str) -> Optional[TypeDeclaration]:
        types = self.by_file.get(path, [])
        if not types:
            return None
        base = os.path.splitext(os.path.basename(path))[0]
        for declaration in types:
            if declaration.simple == base and declaration.parent is None:
                return declaration
        for declaration in types:
            if declaration.parent is None:
                return declaration
        return types[0]

    def resolve_type(self, name: str, context: Optional[TypeDeclaration] = None) -> Optional[TypeDeclaration]:
        clean = name.strip().replace("+", ".").replace("global::", "")
        if not clean:
            return None
        if clean in self.by_full:
            return self.by_full[clean]
        if context is not None:
            prefix = context.full.rsplit(".", 1)[0]
            for candidate in (f"{prefix}.{clean}", f"{context.namespace}.{clean}"):
                if candidate in self.by_full:
                    return self.by_full[candidate]
        simple = clean.rsplit(".", 1)[-1]
        candidates = self.by_simple.get(simple, [])
        if len(candidates) == 1:
            return candidates[0]
        if candidates:
            # Prefer a type declared in the same file as the context.
            if context is not None:
                same = [item for item in candidates if item.path == context.path]
                if len(same) == 1:
                    return same[0]
            return None
        return None

    def base_chain(self, declaration: TypeDeclaration) -> List[TypeDeclaration]:
        chain: List[TypeDeclaration] = []
        current: Optional[TypeDeclaration] = declaration
        seen = set()
        while current is not None and current.full not in seen:
            seen.add(current.full)
            chain.append(current)
            base = None
            for name in current.base_names:
                candidate = self.resolve_type(name.split("<", 1)[0], current)
                if candidate is not None and candidate.kind in ("class", "struct"):
                    base = candidate
                    break
            current = base
        return chain

    def is_a(self, declaration: TypeDeclaration, simple_base: str) -> bool:
        return any(item.simple == simple_base for item in self.base_chain(declaration))

    def find_methods(self, declaration: TypeDeclaration, name: str, public_only: bool = True) -> List[Method]:
        found: List[Method] = []
        seen: set = set()
        for current in self.base_chain(declaration):
            for method in current.methods:
                if method.name != name:
                    continue
                if public_only and not method.public:
                    continue
                key = tuple(parameter.canonical for parameter in method.parameters)
                if key in seen:
                    continue
                seen.add(key)
                found.append(method)
        return found

    def enclosing(self, path: str, token_index: int) -> Tuple[Optional[TypeDeclaration], Optional[Method]]:
        tokenized = self.sources.get(path)
        if tokenized is None:
            return None, None
        owner = None
        for declaration in self.by_file.get(path, []):
            if declaration.body_start < token_index < declaration.body_end:
                if owner is None or (declaration.body_end - declaration.body_start) < (owner.body_end - owner.body_start):
                    owner = declaration
        method = None
        if owner is not None:
            for candidate in owner.methods:
                if candidate.body_start <= token_index <= candidate.body_end:
                    if method is None or candidate.body_end > method.body_end:
                        method = candidate
        return owner, method

    def method_display(self, path: str, token_index: int) -> str:
        owner, method = self.enclosing(path, token_index)
        owner_name = owner.simple if owner is not None else "?"
        method_name = method.name if method is not None else "(initializer)"
        return f"{owner_name}.{method_name}"

    def all_calls(self, name: str) -> Iterator[Tuple[str, int, Tokenized, int]]:
        for path, tokenized in self.sources.items():
            tokens = tokenized.tokens
            for index, token in enumerate(tokens):
                if token.text == name and index + 1 < len(tokens) and tokens[index + 1].text == "(":
                    yield path, index, tokenized, index + 2
