"""Structural reader for Unity's YAML subset.

Unity writes one mapping per document, two-space indentation, block
sequences at their key's indentation and flow mappings such as
``{fileID: 123, guid: ..., type: 3}``. This module parses that subset into
documents and nodes; it does not use line regular expressions to find
fields. The document header is the only line grammar it matches.

The model mirrors ``tools/namecheck/UnityYaml.cs`` (documents, class id,
file id, nested mappings and sequences) so analysis tools can reason about
prefabs and scenes the same way the name checker does. It also keeps flow
mapping keys, block scalars and quoted values because the inventory needs
argument values and object references, not only field names.
"""

import os
from dataclasses import dataclass, field
from typing import Dict, Iterable, Iterator, List, Optional, Tuple

_HEADER_PREFIX = "--- !u!"


class YamlError(ValueError):
    """A file did not match Unity's YAML subset."""

    def __init__(self, path: str, line: int, message: str):
        super().__init__(f"{path}:{line}: {message}")
        self.path = path
        self.line = line


@dataclass
class Node:
    """One key/value mapping entry or one sequence item."""

    key: str = ""
    value: str = ""
    line: int = 0
    is_item: bool = False
    children: List["Node"] = field(default_factory=list)
    items: List["Node"] = field(default_factory=list)
    flow: Optional[Dict[str, str]] = None

    def child(self, key: str) -> Optional["Node"]:
        for node in self.children:
            if node.key == key:
                return node
        return None

    def child_value(self, key: str) -> str:
        node = self.child(key)
        return "" if node is None else node.value

    def walk(self) -> Iterator["Node"]:
        yield self
        for child in self.children:
            yield from child.walk()
        for item in self.items:
            yield from item.walk()

    def walk_mappings(self) -> Iterator["Node"]:
        """Yield every node that has children (a mapping, not a scalar)."""
        for node in self.walk():
            if node.children:
                yield node


@dataclass
class Document:
    path: str
    class_id: int
    file_id: int
    stripped: bool
    type_name: str
    line: int
    children: List[Node] = field(default_factory=list)

    def child(self, key: str) -> Optional[Node]:
        for node in self.children:
            if node.key == key:
                return node
        return None

    def child_value(self, key: str) -> str:
        node = self.child(key)
        return "" if node is None else node.value

    def walk(self) -> Iterator[Node]:
        for child in self.children:
            yield from child.walk()


def _indent(text: str) -> int:
    return len(text) - len(text.lstrip(" "))


def _is_blank(text: str) -> bool:
    stripped = text.lstrip()
    return not stripped or stripped.startswith("#")


def _split_key(text: str) -> Tuple[str, str]:
    """Split ``key: value`` at the first unquoted colon that ends a key."""
    if text[:1] in ("'", '"'):
        quote = text[0]
        i = 1
        while i < len(text):
            if text[i] == "\\" and quote == '"':
                i += 2
                continue
            if text[i] == quote:
                if quote == "'" and i + 1 < len(text) and text[i + 1] == "'":
                    i += 2
                    continue
                break
            i += 1
        if i < len(text):
            tail = text[i + 1 :].lstrip()
            if tail.startswith(":"):
                return _unquote(text[: i + 1]), tail[1:].strip()
    i = 0
    while i < len(text):
        if text[i] == ":" and (i + 1 == len(text) or text[i + 1] in " \t"):
            return text[:i].strip(), text[i + 1 :].strip()
        i += 1
    raise ValueError(f"not a mapping entry: {text!r}")


def _unquote(text: str) -> str:
    text = text.strip()
    if len(text) >= 2 and text[0] == '"' and text[-1] == '"':
        return _unescape_double(text[1:-1])
    if len(text) >= 2 and text[0] == "'" and text[-1] == "'":
        return text[1:-1].replace("''", "'")
    return text


def _closed_quoted(text: str) -> bool:
    """Whether a scalar starting with a quote closes it on the same line."""
    if not text or text[0] not in ("'", '"'):
        return True
    quote = text[0]
    i = 1
    while i < len(text):
        if quote == '"' and text[i] == "\\":
            i += 2
            continue
        if quote == "'" and text[i] == "'" and i + 1 < len(text) and text[i + 1] == "'":
            i += 2
            continue
        if text[i] == quote:
            return True
        i += 1
    return False


def _unescape_double(text: str) -> str:
    out = []
    i = 0
    escapes = {
        "0": "\0",
        "a": "\a",
        "b": "\b",
        "t": "\t",
        "n": "\n",
        "v": "\v",
        "f": "\f",
        "r": "\r",
        "e": "\x1b",
        '"': '"',
        "\\": "\\",
        "/": "/",
        " ": " ",
    }
    while i < len(text):
        char = text[i]
        if char != "\\" or i + 1 >= len(text):
            out.append(char)
            i += 1
            continue
        code = text[i + 1]
        if code in escapes:
            out.append(escapes[code])
            i += 2
            continue
        if code == "x" and i + 4 <= len(text):
            out.append(chr(int(text[i + 2 : i + 4], 16)))
            i += 4
            continue
        if code == "u" and i + 6 <= len(text):
            out.append(chr(int(text[i + 2 : i + 6], 16)))
            i += 6
            continue
        if code == "U" and i + 10 <= len(text):
            out.append(chr(int(text[i + 2 : i + 10], 16)))
            i += 10
            continue
        out.append(code)
        i += 2
    return "".join(out)


def _parse_flow(text: str) -> Dict[str, str]:
    """Parse Unity's one-line flow mapping, including nested brace values."""
    text = text.strip()
    if not (text.startswith("{") and text.endswith("}")):
        raise ValueError(f"not a flow mapping: {text!r}")
    body = text[1:-1]
    parts: List[str] = []
    start = 0
    depth = 0
    quote = ""
    i = 0
    while i < len(body):
        char = body[i]
        if quote:
            if char == "\\" and quote == '"':
                i += 2
                continue
            if char == quote:
                quote = ""
            i += 1
            continue
        if char in ("'", '"'):
            quote = char
        elif char in "{[":
            depth += 1
        elif char in "}]":
            depth -= 1
        elif char == "," and depth == 0:
            parts.append(body[start:i])
            start = i + 1
        i += 1
    parts.append(body[start:])
    result: Dict[str, str] = {}
    for part in parts:
        if not part.strip():
            continue
        colon = _find_flow_colon(part)
        if colon < 0:
            raise ValueError(f"not a flow mapping entry: {part!r}")
        key = _unquote(part[:colon].strip())
        value = part[colon + 1 :].strip()
        result[key] = _unquote(value)
    return result


def _find_flow_colon(text: str) -> int:
    depth = 0
    quote = ""
    i = 0
    while i < len(text):
        char = text[i]
        if quote:
            if char == "\\" and quote == '"':
                i += 2
                continue
            if char == quote:
                quote = ""
            i += 1
            continue
        if char in ("'", '"'):
            quote = char
        elif char in "{[":
            depth += 1
        elif char in "}]":
            depth -= 1
        elif char == ":" and depth == 0:
            return i
        i += 1
    return -1


def _parse_flow_sequence(text: str) -> List[str]:
    text = text.strip()
    if not (text.startswith("[") and text.endswith("]")):
        raise ValueError(f"not a flow sequence: {text!r}")
    body = text[1:-1]
    if not body.strip():
        return []
    parts: List[str] = []
    start = 0
    depth = 0
    quote = ""
    i = 0
    while i < len(body):
        char = body[i]
        if quote:
            if char == "\\" and quote == '"':
                i += 2
                continue
            if char == quote:
                quote = ""
            i += 1
            continue
        if char in ("'", '"'):
            quote = char
        elif char in "{[":
            depth += 1
        elif char in "}]":
            depth -= 1
        elif char == "," and depth == 0:
            parts.append(body[start:i])
            start = i + 1
        i += 1
    parts.append(body[start:])
    return [_unquote(part.strip()) for part in parts if part.strip()]


@dataclass
class _Lines:
    text: List[str]

    def non_blank(self, index: int) -> int:
        while index < len(self.text) and _is_blank(self.text[index]):
            index += 1
        return index


def _parse_block(lines: _Lines, index: int, indent: int, path: str) -> Tuple[List[Node], int]:
    """Parse a mapping at exactly ``indent``. Returns nodes and the next line."""
    nodes: List[Node] = []
    while index < len(lines.text):
        raw = lines.text[index]
        if _is_blank(raw):
            index += 1
            continue
        if raw.startswith(_HEADER_PREFIX) or raw.startswith("---"):
            break
        current = _indent(raw)
        if current < indent:
            break
        if current > indent:
            raise YamlError(path, index + 1, f"unexpected indentation {current}, expected {indent}")
        trimmed = raw.strip()
        if trimmed.startswith("- ") or trimmed == "-":
            break
        try:
            key, value = _split_key(trimmed)
        except ValueError as error:
            raise YamlError(path, index + 1, str(error)) from error
        node = Node(key=key, value=value, line=index + 1)
        index += 1

        if value[:1] in ("'", '"') and not _closed_quoted(value):
            # Unity writes line breaks inside a quoted string as a real
            # newline in the scalar. Consume the indented continuation.
            pieces = [value]
            closed = False
            while index < len(lines.text):
                continuation = lines.text[index]
                pieces.append(continuation.strip())
                index += 1
                if _closed_quoted(" ".join(pieces)):
                    closed = True
                    break
            if not closed:
                raise YamlError(path, node.line, "unterminated quoted scalar")
            value = _unquote(" ".join(pieces))
            node.value = value
        elif value.startswith("{") and value.endswith("}"):
            try:
                node.flow = _parse_flow(value)
            except ValueError as error:
                raise YamlError(path, index, str(error)) from error
        elif value.startswith("[") and value.endswith("]"):
            try:
                node.items = [Node(value=item, line=index) for item in _parse_flow_sequence(value)]
            except ValueError as error:
                raise YamlError(path, index, str(error)) from error
        elif value in ("|", ">", "|-", ">-", "|+", ">+") or value[:1] in ("|", ">") and len(value) <= 3:
            # A block scalar's body is not needed; skip its indentation.
            while index < len(lines.text):
                if _is_blank(lines.text[index]):
                    index += 1
                    continue
                if _indent(lines.text[index]) <= indent:
                    break
                index += 1
            node.value = ""
        elif value == "":
            probe = lines.non_blank(index)
            if probe < len(lines.text):
                next_raw = lines.text[probe]
                next_indent = _indent(next_raw)
                next_trimmed = next_raw.strip()
                if next_indent > indent:
                    if next_trimmed.startswith("- ") or next_trimmed == "-":
                        node.items, index = _parse_sequence(lines, probe, next_indent, path)
                    else:
                        node.children, index = _parse_block(lines, probe, next_indent, path)
                elif next_indent == indent and (next_trimmed.startswith("- ") or next_trimmed == "-"):
                    node.items, index = _parse_sequence(lines, probe, next_indent, path)
        nodes.append(node)
    return nodes, index


def _parse_sequence(lines: _Lines, index: int, indent: int, path: str) -> Tuple[List[Node], int]:
    items: List[Node] = []
    while index < len(lines.text):
        raw = lines.text[index]
        if _is_blank(raw):
            index += 1
            continue
        if raw.startswith(_HEADER_PREFIX) or raw.startswith("---"):
            break
        if _indent(raw) != indent:
            break
        trimmed = raw.strip()
        if not (trimmed.startswith("- ") or trimmed == "-"):
            break
        rest = trimmed[1:].lstrip()
        item = Node(is_item=True, line=index + 1)
        index += 1

        if not rest:
            probe = lines.non_blank(index)
            if probe < len(lines.text) and _indent(lines.text[probe]) > indent:
                if lines.text[probe].strip().startswith("- "):
                    item.items, index = _parse_sequence(lines, probe, _indent(lines.text[probe]), path)
                else:
                    item.children, index = _parse_block(lines, probe, _indent(lines.text[probe]), path)
            items.append(item)
            continue

        if rest.startswith("{") and rest.endswith("}"):
            item.flow = _parse_flow(rest)
            items.append(item)
            continue

        try:
            key, value = _split_key(rest)
        except ValueError:
            item.value = _unquote(rest)
            items.append(item)
            continue

        first = Node(key=key, value=value, line=index)
        if value.startswith("{") and value.endswith("}"):
            first.flow = _parse_flow(value)
        elif value == "":
            probe = lines.non_blank(index)
            if probe < len(lines.text) and _indent(lines.text[probe]) > indent + 1:
                if lines.text[probe].strip().startswith("- "):
                    first.items, index = _parse_sequence(lines, probe, _indent(lines.text[probe]), path)
                else:
                    first.children, index = _parse_block(lines, probe, _indent(lines.text[probe]), path)
        item.children.append(first)

        # The remaining keys of a sequence item's mapping line up two
        # columns after the dash (Unity's sequence indentation).
        continuation = lines.non_blank(index)
        if continuation < len(lines.text):
            next_indent = _indent(lines.text[continuation])
            if next_indent > indent:
                more, index = _parse_block(lines, continuation, next_indent, path)
                item.children.extend(more)
        items.append(item)
    return items, index


def parse_text(text: str, path: str = "<text>") -> List[Document]:
    """Parse a Unity YAML file (or a headerless .meta file) into documents."""
    if text.startswith("\ufeff"):
        text = text[1:]
    lines = _Lines(text.splitlines())
    documents: List[Document] = []
    index = 0
    while index < len(lines.text):
        raw = lines.text[index]
        stripped = False
        class_id = 0
        file_id = 0
        header = False
        if raw.startswith(_HEADER_PREFIX):
            header = True
            rest = raw[len(_HEADER_PREFIX) :].strip()
            parts = rest.split()
            if len(parts) < 2 or not parts[0].isdigit() or not parts[1].startswith("&"):
                raise YamlError(path, index + 1, f"invalid document header: {raw!r}")
            class_id = int(parts[0])
            file_id = int(parts[1][1:])
            stripped = "stripped" in parts[2:]
            index += 1
        elif raw.startswith("---"):
            index += 1
            continue
        elif raw.lstrip().startswith("%"):
            index += 1
            continue

        probe = lines.non_blank(index)
        if probe >= len(lines.text):
            break
        if lines.text[probe].startswith(_HEADER_PREFIX) or lines.text[probe].startswith("---"):
            documents.append(Document(path, class_id, file_id, stripped, "", probe + 1))
            index = probe
            continue

        type_name = ""
        if not header:
            while probe < len(lines.text) and lines.text[probe].lstrip().startswith("%"):
                probe += 1
            if probe >= len(lines.text):
                break
            index = probe
        if header:
            type_line = lines.text[probe].strip()
            if not type_line.endswith(":"):
                raise YamlError(path, probe + 1, f"missing document type: {type_line!r}")
            type_name = type_line[:-1]
            index = probe + 1
        else:
            index = probe

        probe = lines.non_blank(index)
        if probe < len(lines.text) and lines.text[probe].startswith(_HEADER_PREFIX):
            if not header:
                # Directives before the first document header do not make an
                # empty headerless document.
                index = probe
                continue
            documents.append(Document(path, class_id, file_id, stripped, type_name, probe + 1))
            index = probe
            continue
        if probe >= len(lines.text):
            break

        children, index = _parse_block(lines, probe, _indent(lines.text[probe]), path)
        documents.append(Document(path, class_id, file_id, stripped, type_name, probe + 1, children))
    return documents


def parse_file(path: str) -> List[Document]:
    with open(path, encoding="utf-8", errors="replace") as handle:
        return parse_text(handle.read(), path)


def document_by_id(documents: Iterable[Document]) -> Dict[int, Document]:
    result: Dict[int, Document] = {}
    for document in documents:
        result.setdefault(document.file_id, document)
    return result


def file_id(value: str) -> int:
    """The fileID of ``{fileID: 123, ...}``, 0 when the reference is null."""
    value = value.strip()
    if not value:
        return 0
    if value.startswith("{"):
        try:
            return int(_parse_flow(value).get("fileID", "0"))
        except (ValueError, TypeError):
            return 0
    try:
        return int(value)
    except ValueError:
        return 0


def reference(value: str) -> Dict[str, str]:
    """A Unity object reference as a dict with fileID/guid/type strings."""
    value = value.strip()
    if not value:
        return {}
    if value.startswith("{"):
        try:
            return _parse_flow(value)
        except ValueError:
            return {}
    return {"fileID": value}


def has_guid(value: str) -> bool:
    return "guid" in reference(value)


def build_guid_index(root: str) -> Tuple[Dict[str, str], Dict[str, str]]:
    """Map script GUIDs to asset paths and back, from ``.meta`` files."""
    guid_to_path: Dict[str, str] = {}
    path_to_guid: Dict[str, str] = {}
    assets = os.path.join(root, "Assets")
    for directory, _, files in os.walk(assets):
        for name in files:
            if not name.endswith(".meta"):
                continue
            meta = os.path.join(directory, name)
            asset = os.path.relpath(meta[:-5], root)
            try:
                documents = parse_file(meta)
            except (OSError, YamlError):
                continue
            if not documents:
                continue
            guid = documents[0].child_value("guid").strip()
            if len(guid) != 32 or any(char not in "0123456789abcdef" for char in guid):
                continue
            guid_to_path.setdefault(guid, asset)
            path_to_guid.setdefault(asset, guid)
    return guid_to_path, path_to_guid
