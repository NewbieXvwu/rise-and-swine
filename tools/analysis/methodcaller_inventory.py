#!/usr/bin/env python3
"""Inventory every MethodCaller and PullButton reference in Unity data.

The inventory is structural: ``unity_yaml`` parses prefabs, scenes and assets
into documents and nodes, ``csharp_index`` finds the owner and target types
and the MethodCaller.SetMethod call sites. No line regular expression is used
to find a serialized method or component name.

Usage:
    python3 tools/analysis/methodcaller_inventory.py
    python3 tools/analysis/methodcaller_inventory.py --json out.json
    python3 tools/analysis/methodcaller_inventory.py --strict
    python3 tools/analysis/methodcaller_inventory.py --verify tools/analysis/press-action-manifests/batch-1.json

``--strict`` exits non-zero for a data or code surprise the migration note
must explain: an unresolved method, a target component that is not attached,
a runtime-wired slot, a non-nameof SetMethod name, or a second PullButton
receiver.
"""

import argparse
import json
import os
import subprocess
import sys
from collections import Counter, defaultdict
from dataclasses import asdict, dataclass, field
from typing import Dict, Iterable, Iterator, List, Optional, Sequence, Tuple

import csharp_index
import unity_yaml

ASSET_EXTENSIONS = (".prefab", ".unity", ".asset")
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

# Namecheck's list of MethodCaller entries that are already stale today.
KNOWN_METHODCALLERS = os.path.join("tools", "namecheck", "known-methodcallers.txt")
REFLECTION_SITES = os.path.join("tools", "format", "RenameMembers", "reflection-sites.txt")


@dataclass
class Argument:
    type_name: str
    name: str
    string_value: str
    int_value: str
    bool_value: str

    @property
    def kind(self) -> str:
        simple = self.type_name.replace("+", ".")
        if simple == "System.String":
            return "string"
        if simple == "System.Int32":
            return "int"
        if simple == "System.Boolean":
            return "bool"
        if simple == "System.Single":
            return "float"
        if simple.endswith("+Type") or self.type_name.endswith("+Type") or "." in simple:
            return "enum:" + simple.rsplit(".", 1)[-1]
        return simple or "unknown"

    @property
    def value(self) -> str:
        if self.type_name in ("System.Int32",):
            return self.int_value
        if self.type_name in ("System.Boolean",):
            return self.bool_value
        return self.string_value


@dataclass
class Site:
    kind: str
    asset: str
    line: int
    owner_type: str
    owner_path: str
    owner_id: int
    field: str
    target_ref: str
    target_path: str
    target_component: str
    target_attached: str
    method: str
    arguments: List[Argument] = field(default_factory=list)
    state: str = ""
    trigger: str = ""
    event_type: str = ""
    resolution: str = ""
    receivers: str = ""
    resolved_parameters: List[str] = field(default_factory=list)
    effective_arguments: List[str] = field(default_factory=list)
    note: str = ""

    @property
    def argument_kinds(self) -> str:
        return ",".join(argument.kind for argument in self.arguments) or "none"

    @property
    def argument_values(self) -> str:
        values = []
        for argument in self.arguments:
            value = argument.value
            if argument.type_name == "System.Boolean":
                value = "true" if value in ("1", "True", "true") else "false"
            if value == "":
                value = '""'
            values.append(value)
        return "|".join(values) or "-"

    @property
    def effective_values(self) -> str:
        return "|".join(self.effective_arguments) or "-"


@dataclass
class SetMethodCall:
    asset: str
    line: int
    containing: str
    receiver: str
    target: str
    target_type: str
    names: List[str]
    name_expression: str
    arguments: str
    argument_count: int
    uses_nameof: bool
    uses_const: bool
    note: str = ""


@dataclass
class FieldRead:
    asset: str
    line: int
    containing: str
    expression: str
    kind: str
    note: str = ""


@dataclass
class Inventory:
    sites: List[Site] = field(default_factory=list)
    setmethod_calls: List[SetMethodCall] = field(default_factory=list)
    pullbutton_reads: List[FieldRead] = field(default_factory=list)
    methodcaller_reads: List[FieldRead] = field(default_factory=list)
    warnings: List[str] = field(default_factory=list)
    assets: List[str] = field(default_factory=list)

    def pairs(self) -> List[Tuple[str, str, str, int, int]]:
        grouped: Dict[Tuple[str, str, str], List[Site]] = defaultdict(list)
        for site in self.sites:
            grouped[(site.kind, site.target_component, site.method)].append(site)
        rows = []
        for (kind, component, method), sites in grouped.items():
            rows.append((kind, component, method, len(sites), len({site.asset for site in sites})))
        return sorted(rows, key=lambda row: (row[0], -row[3], row[1], row[2]))


class AssetContext:
    def __init__(self, path: str):
        self.path = path
        self.documents = unity_yaml.parse_file(path)
        self.by_id: Dict[int, unity_yaml.Document] = {}
        for document in self.documents:
            self.by_id.setdefault(document.file_id, document)
        self.transform_by_gameobject: Dict[int, unity_yaml.Document] = {}
        self.gameobject_by_transform: Dict[int, int] = {}
        for document in self.documents:
            if document.class_id not in (4, 224):
                continue
            gameobject = unity_yaml.file_id(document.child_value("m_GameObject"))
            if gameobject:
                self.transform_by_gameobject.setdefault(gameobject, document)
                self.gameobject_by_transform.setdefault(document.file_id, gameobject)

    def document(self, document_id: int) -> Optional[unity_yaml.Document]:
        return self.by_id.get(document_id)

    def gameobject_name(self, document_id: int) -> str:
        document = self.by_id.get(document_id)
        if document is None:
            return "?"
        return document.child_value("m_Name") or "?"

    def path_of_gameobject(self, document_id: int, seen: Optional[set] = None) -> str:
        if not document_id:
            return "(none)"
        seen = set() if seen is None else seen
        if document_id in seen:
            return "(cycle)"
        seen.add(document_id)
        document = self.by_id.get(document_id)
        if document is None:
            return f"(fileID {document_id} not in file)"
        if document.class_id != 1 and not document.stripped:
            return f"(fileID {document_id} is class {document.class_id}, not a GameObject)"
        name = document.child_value("m_Name") or "?"
        transform = self.transform_by_gameobject.get(document_id)
        if transform is None:
            if document.stripped:
                return f"<stripped prefab object {document_id}>/{name}"
            return "/" + name
        parent_transform = unity_yaml.file_id(transform.child_value("m_Father"))
        if parent_transform:
            parent_gameobject = self.gameobject_by_transform.get(parent_transform)
            if parent_gameobject:
                return self.path_of_gameobject(parent_gameobject, seen) + "/" + name
            parent_document = self.by_id.get(parent_transform)
            if parent_document is not None and parent_document.stripped:
                return f"<stripped prefab parent {parent_transform}>/{name}"
        if document.stripped:
            source = unity_yaml.reference(document.child_value("m_CorrespondingSourceObject"))
            extra = f" (source fileID {source.get('fileID', '?')})" if source else ""
            return f"<stripped prefab root {document_id}>/{name}{extra}"
        return "/" + name

    def path_of_document(self, document: unity_yaml.Document) -> str:
        gameobject = unity_yaml.file_id(document.child_value("m_GameObject"))
        if gameobject:
            return self.path_of_gameobject(gameobject)
        return "?"

    def components(self, gameobject_id: int) -> List[unity_yaml.Document]:
        document = self.by_id.get(gameobject_id)
        if document is None or document.class_id != 1:
            return []
        result: List[unity_yaml.Document] = []
        components = document.child("m_Component")
        if components is None:
            return result
        for item in components.items:
            reference = item.child("component") or item
            component_id = unity_yaml.file_id(reference.value)
            component = self.by_id.get(component_id)
            if component is not None:
                result.append(component)
        return result


def script_guid(document: unity_yaml.Document) -> Optional[str]:
    script = document.child("m_Script")
    if script is None:
        return None
    reference = unity_yaml.reference(script.value)
    return reference.get("guid")


def owner_type_for(
    context: AssetContext, document: unity_yaml.Document, guid_to_path: Dict[str, str], code: csharp_index.CodeIndex
) -> Optional[csharp_index.TypeDeclaration]:
    guid = script_guid(document)
    if guid is None:
        return None
    path = guid_to_path.get(guid)
    if path is None:
        return None
    return code.primary_type(path)


def find_methodcaller_mappings(document: unity_yaml.Document) -> Iterator[Tuple[str, unity_yaml.Node]]:
    """Yield (field path, mapping node) for every serialized MethodCaller."""

    def walk(node: unity_yaml.Node, path: List[str]) -> Iterator[Tuple[str, unity_yaml.Node]]:
        if node.child("m_methodToInvoke") is not None or (
            node.child("m_targetComponent") is not None and node.child("m_parameters") is not None
        ):
            yield ".".join(path), node
            return
        for child in node.children:
            yield from walk(child, path + [child.key])

    for field in document.children:
        yield from walk(field, [field.key])


def parse_known_methodcallers(root: str) -> Dict[Tuple[str, str, str], str]:
    known: Dict[Tuple[str, str, str], str] = {}
    path = os.path.join(root, KNOWN_METHODCALLERS)
    if not os.path.isfile(path):
        return known
    with open(path, encoding="utf-8") as handle:
        for line in handle:
            line = line.strip()
            if not line or line.startswith("#"):
                continue
            parts = line.split("\t")
            if len(parts) >= 4:
                known[(parts[0], parts[1], parts[2])] = parts[3]
    return known


def argument_list(node: Optional[unity_yaml.Node]) -> List[Argument]:
    if node is None:
        return []
    if node.value == "[]":
        return []
    result: List[Argument] = []
    for item in node.items:
        result.append(
            Argument(
                type_name=item.child_value("typeName").strip(),
                name=item.child_value("name").strip(),
                string_value=item.child_value("stringValue"),
                int_value=item.child_value("intValue").strip(),
                bool_value=item.child_value("boolValue").strip(),
            )
        )
    return result


def owner_trigger(
    owner: Optional[csharp_index.TypeDeclaration],
    document: unity_yaml.Document,
    code: csharp_index.CodeIndex,
) -> Tuple[str, str]:
    event = ""
    event_node = document.child("eventToSend")
    if event_node is not None:
        event_type = event_node.child("m_event")
        if event_type is not None:
            value = event_type.child_value("m_eventType").strip()
            if value not in ("", "0"):
                event = value
    if owner is not None and code.is_a(owner, "Button"):
        flags = []
        for key, label in (("activateOnPress", "press"), ("activateOnRelease", "release"), ("activateOnHold", "hold")):
            if document.child_value(key).strip() in ("1", "true", "True"):
                flags.append(label)
        if not flags:
            flags.append("code-or-parent")
        return "Button.OnActivate (" + "+".join(flags) + ")", event
    if owner is not None and code.is_a(owner, "AnimatedButton"):
        return "AnimatedButton.OnActivate (press)", event
    if owner is not None and owner.simple == "PullButton":
        return "PullButton.Activate (tap after ActivateSequence or drag)", event
    return "unknown owner", event


def setmethod_target_type(
    arg: str,
    qualifier: Optional[str],
    containing: Optional[csharp_index.TypeDeclaration],
) -> str:
    if qualifier:
        return qualifier
    text = " ".join(arg.split())
    if text == "this" and containing is not None:
        return containing.full
    marker = "GetComponent<"
    if marker in text:
        start = text.index(marker) + len(marker)
        depth = 1
        index = start
        while index < len(text) and depth:
            if text[index] == "<":
                depth += 1
            elif text[index] == ">":
                depth -= 1
            index += 1
        if depth == 0:
            return text[start : index - 1].strip()
    return ""


def nameof_parts(expression: str) -> List[Tuple[Optional[str], str]]:
    """The (qualifier, method) pairs of every nameof in an expression."""
    stripped = expression.strip()
    while stripped.startswith("("):
        depth = 0
        match = -1
        for index, char in enumerate(stripped):
            if char == "(":
                depth += 1
            elif char == ")":
                depth -= 1
                if depth == 0:
                    match = index
                    break
        if match != len(stripped) - 1:
            break
        stripped = stripped[1:-1].strip()
    parts: List[Tuple[Optional[str], str]] = []
    position = 0
    while position < len(stripped):
        marker = stripped.find("nameof", position)
        if marker < 0:
            break
        prefix = stripped[:marker].rstrip()
        if prefix and (prefix[-1].isalnum() or prefix[-1] in "_@."):
            position = marker + 6
            continue
        open_paren = stripped.find("(", marker + 6)
        if open_paren < 0:
            break
        depth = 1
        index = open_paren + 1
        while index < len(stripped) and depth:
            if stripped[index] == "(":
                depth += 1
            elif stripped[index] == ")":
                depth -= 1
            index += 1
        if depth:
            break
        argument = stripped[open_paren + 1 : index - 1].strip()
        if "." in argument:
            qualifier, method = argument.rsplit(".", 1)
            parts.append((qualifier.strip(), method.strip()))
        else:
            parts.append((None, argument))
        position = index
    return parts


def receiver_text(tokenized: csharp_index.Tokenized, dot_index: int) -> str:
    """The member chain immediately left of ``.<name>``, without statements."""
    tokens = tokenized.tokens
    index = dot_index - 1
    depth = 0
    start = index
    while index >= 0:
        text = tokens[index].text
        if text in (")", "]"):
            depth += 1
            index -= 1
            continue
        if text in ("(", "["):
            if depth:
                depth -= 1
                index -= 1
                continue
            break
        if depth == 0 and text in (";", "{", "}", "=", ",", "return", "?", ":"):
            break
        start = index
        index -= 1
    return tokenized.original(start, dot_index - 1)


def count_call_arguments(expression: str) -> int:
    text = " ".join(expression.split())
    if not text:
        return 0
    for marker in ("new object[]", "new object []", "new[]", "new []"):
        if text.startswith(marker):
            brace = text.find("{")
            close = text.rfind("}")
            if brace >= 0 and close > brace:
                body = text[brace + 1 : close]
                depth = 0
                count = 0
                for char in body:
                    if char in "([{<":
                        depth += 1
                    elif char in ")]}>":
                        depth = max(0, depth - 1)
                    elif char == "," and depth == 0:
                        count += 1
                return count + 1 if body.strip() else 0
    return 1


def scan_code(root: str, code: csharp_index.CodeIndex) -> Tuple[List[SetMethodCall], List[FieldRead], List[FieldRead], List[str]]:
    calls: List[SetMethodCall] = []
    pullbutton_reads: List[FieldRead] = []
    methodcaller_reads: List[FieldRead] = []
    warnings: List[str] = []

    for path, tokenized in sorted(code.sources.items()):
        tokens = tokenized.tokens
        for index, token in enumerate(tokens):
            if token.text == "SetMethod" and index > 0 and index + 1 < len(tokens):
                if tokens[index - 1].text != "." or tokens[index + 1].text != "(":
                    continue
                open_index = index + 1
                close_index = tokenized.match.get(open_index)
                if close_index is None:
                    continue
                owner, method = code.enclosing(path, index)
                containing = f"{owner.simple}.{method.name}" if owner and method else (owner.simple if owner else "?")
                receiver = receiver_text(tokenized, index - 1)
                parts = _split_call_arguments(tokenized, open_index, close_index)
                target = tokenized.original(parts[0][0], parts[0][1]) if parts else ""
                name_expression = tokenized.original(parts[1][0], parts[1][1]) if len(parts) > 1 else ""
                argument_expression = tokenized.original(parts[2][0], parts[2][1]) if len(parts) > 2 else ""
                names = nameof_parts(name_expression)
                target_type = setmethod_target_type(target, names[0][0] if names else None, owner)
                calls.append(
                    SetMethodCall(
                        asset=path,
                        line=token.line,
                        containing=containing,
                        receiver=receiver,
                        target=target,
                        target_type=target_type,
                        names=[f"{qualifier + '.' if qualifier else ''}{method_name}" for qualifier, method_name in names],
                        name_expression=name_expression,
                        arguments=argument_expression,
                        argument_count=count_call_arguments(argument_expression),
                        uses_nameof=bool(names),
                        uses_const=False,
                        note="" if names else "not nameof",
                    )
                )
                if not names:
                    warnings.append(f"{path}:{token.line}: SetMethod name is not nameof(...): {name_expression}")
        # PullButton.methodToCall reads.        # PullButton.methodToCall reads. The field is private and read only
        # inside PullButton, so restrict by enclosing type to avoid Button's
        # differently typed methodToCall field.
        for index, token in enumerate(tokens):
            if token.text != "methodToCall":
                continue
            owner, method = code.enclosing(path, index)
            if owner is None or owner.simple != "PullButton":
                continue
            containing = f"PullButton.{method.name}" if method else "PullButton.(initializer)"
            previous = tokens[index - 1].text if index > 0 else ""
            following = tokens[index + 1].text if index + 1 < len(tokens) else ""
            if previous == "string":
                kind = "declaration"
            elif previous == "nameof":
                kind = "nameof"
            elif following == "=":
                kind = "write"
            else:
                kind = "read"
            line_start = tokenized.original(index - 4 if index >= 4 else 0, min(len(tokens) - 1, index + 4))
            pullbutton_reads.append(FieldRead(path, token.line, containing, line_start, kind, ""))
        # Adjacent MethodCaller reads in game code, tests and TestSupport.
        for index, token in enumerate(tokens):
            if token.text != "MethodToCall":
                continue
            owner, method = code.enclosing(path, index)
            if owner is None:
                continue
            following = tokens[index + 1].text if index + 1 < len(tokens) else ""
            if following not in (".", "!", "=", ")"):
                continue
            text = tokenized.original(max(0, index - 2), min(len(tokens) - 1, index + 4))
            containing = f"{owner.simple}.{method.name}" if method else f"{owner.simple}.(initializer)"
            kind = "read"
            if following == "." and index + 2 < len(tokens):
                kind = "read." + tokens[index + 2].text
            methodcaller_reads.append(FieldRead(path, token.line, containing, text, kind, ""))

    # A string literal "methodToCall" would be a reflection read the syntax
    # walk above cannot see.
    for path, tokenized in sorted(code.sources.items()):
        for token in tokenized.tokens:
            if token.kind == "string" and token.text.strip('"') == "methodToCall":
                warnings.append(f"{path}:{token.line}: string literal \"methodToCall\" (reflection read?)")

    return calls, pullbutton_reads, methodcaller_reads, warnings


def _split_call_arguments(
    tokenized: csharp_index.Tokenized, open_index: int, close_index: int
) -> List[Tuple[int, int]]:
    tokens = tokenized.tokens
    parts: List[Tuple[int, int]] = []
    start = open_index + 1
    depth = 0
    index = start
    while index < close_index:
        token = tokens[index]
        if token.text in ("(", "[", "{"):
            depth += 1
        elif token.text in (")", "]", "}"):
            depth = max(0, depth - 1)
        elif token.text == "<":
            # A generic argument list; commas inside do not split arguments.
            close_angle = csharp_index._match_angle(tokens, index)
            if close_angle is not None and close_angle < close_index:
                index = close_angle + 1
                continue
        elif token.text == "," and depth == 0:
            if index > start:
                parts.append((start, index - 1))
            start = index + 1
        index += 1
    if start <= close_index - 1:
        parts.append((start, close_index - 1))
    return parts


def same_type(
    stored_name: str,
    parameter: csharp_index.Parameter,
    code: Optional[csharp_index.CodeIndex] = None,
    context: Optional[csharp_index.TypeDeclaration] = None,
) -> bool:
    """Whether a stored Type.FullName names the parameter's type.

    The asset stores the full name (``RiseAndSwine.Online.URLManager+LinkType``)
    and the source writes the name its usings make visible
    (``URLManager.LinkType``), so a first-party type is compared as the
    declaration both resolve to in the C# index; anything else (System types)
    as canonical text.
    """
    stored = csharp_index.canonical_type(stored_name)
    if stored == parameter.canonical:
        return True
    if code is None:
        return False
    found = code.by_full.get(stored)
    declared = code.resolve_type(parameter.display, context)
    return found is not None and declared is not None and found.full == declared.full


def effective_arguments(
    parameters: Sequence[csharp_index.Parameter],
    stored: Sequence[Argument],
    resolution: str,
    code: Optional[csharp_index.CodeIndex] = None,
    context: Optional[csharp_index.TypeDeclaration] = None,
) -> List[str]:
    """Values MethodCaller would pass after PrepareCall rewrites the list.

    PrepareCall takes the method signature and reuses the stored value at
    each index when the type still matches, adds defaults for missing
    indices and nulls the type of extra indices. The typed migration needs
    this effective list, not the raw stored list, for stale entries.
    """
    values: List[str] = []
    for index, parameter in enumerate(parameters):
        expected = parameter.canonical
        if index < len(stored):
            argument = stored[index]
            if same_type(argument.type_name, parameter, code, context):
                if expected == "System.Boolean":
                    values.append("true" if argument.bool_value in ("1", "True", "true") else "false")
                elif expected == "System.Int32":
                    values.append(argument.int_value or "0")
                elif expected == "System.String":
                    values.append(argument.string_value if argument.string_value else '""')
                else:
                    values.append(argument.string_value if argument.string_value else "(enum default)")
                continue
            values.append("(type mismatch, default)")
            continue
        if expected == "System.String":
            values.append('""')
        elif expected == "System.Int32":
            values.append("0")
        elif expected == "System.Boolean":
            values.append("false")
        else:
            values.append("(enum default)")
    if resolution.startswith("param-count") and len(stored) > len(parameters):
        values.append(f"(+{len(stored) - len(parameters)} stored ignored)")
    return values


def inventory(root: str) -> Inventory:
    result = Inventory()
    guid_to_path, _ = unity_yaml.build_guid_index(root)
    scripts = [
        os.path.join(directory, name)[len(root) + 1 :]
        for directory, _, names in os.walk(os.path.join(root, "Assets", "Scripts"))
        for name in names
        if name.endswith(".cs")
    ]
    code = csharp_index.CodeIndex(root, scripts)
    known = parse_known_methodcallers(root)
    assets = []
    for directory, _, names in os.walk(os.path.join(root, "Assets")):
        for name in names:
            if name.endswith(ASSET_EXTENSIONS):
                assets.append(os.path.relpath(os.path.join(directory, name), root))
    assets = [
        asset
        for asset in assets
        if not (asset.startswith(os.path.join("Assets", "Tests")) and os.sep + "Fixtures" + os.sep in asset)
    ]
    assets.sort()
    result.assets = assets

    for asset in assets:
        context = AssetContext(os.path.join(root, asset))
        for document in context.documents:
            owner = owner_type_for(context, document, guid_to_path, code)
            owner_name = owner.simple if owner is not None else "?"
            for field_path, node in find_methodcaller_mappings(document):
                if document.type_name != "MonoBehaviour":
                    result.warnings.append(f"{asset}:{node.line}: MethodCaller mapping outside a MonoBehaviour")
                target_reference = node.child_value("m_targetObject")
                target_id = unity_yaml.file_id(target_reference)
                component = node.child_value("m_targetComponent").strip()
                method = node.child_value("m_methodToInvoke").strip()
                arguments = argument_list(node.child("m_parameters"))
                target_path = context.path_of_gameobject(target_id) if target_id else "(none)"
                attached = "no"
                if target_id:
                    component_names = []
                    for component_doc in context.components(target_id):
                        component_type = owner_type_for(context, component_doc, guid_to_path, code)
                        if component_type is not None:
                            component_names.append(component_type)
                    if component:
                        for component_type in component_names:
                            if component_type.simple == component or code.is_a(component_type, component):
                                attached = "yes"
                                break
                    else:
                        attached = "n/a"
                trigger, event = owner_trigger(owner, document, code)
                site = Site(
                    kind="methodcaller",
                    asset=asset,
                    line=node.child("m_methodToInvoke").line if node.child("m_methodToInvoke") else node.line,
                    owner_type=owner_name,
                    owner_path=context.path_of_document(document),
                    owner_id=document.file_id,
                    field=field_path,
                    target_ref=target_reference.strip(),
                    target_path=target_path,
                    target_component=component,
                    target_attached=attached,
                    method=method,
                    arguments=arguments,
                    trigger=trigger,
                    event_type=event,
                )
                if target_id == 0 and not component and not method and not arguments:
                    site.state = "empty"
                elif target_id == 0:
                    site.state = "runtime"
                elif component and method:
                    site.state = "active"
                else:
                    site.state = "partial"

                if component and method:
                    target_type = code.resolve_type(component, owner)
                    if target_type is None:
                        site.resolution = "component-missing"
                    else:
                        methods = code.find_methods(target_type, method)
                        if not methods:
                            site.resolution = "method-missing"
                        elif len(methods) > 1:
                            site.resolution = "ambiguous"
                            site.resolved_parameters = [
                                "(" + ", ".join(parameter.display for parameter in item.parameters) + ")"
                                for item in methods
                            ]
                        else:
                            resolved = methods[0]
                            site.resolved_parameters = [parameter.display for parameter in resolved.parameters]
                            stored = [argument.type_name for argument in arguments]
                            if len(stored) != len(resolved.parameters):
                                site.resolution = "param-count"
                            else:
                                for stored_type, parameter in zip(stored, resolved.parameters):
                                    if not same_type(stored_type, parameter, code, target_type):
                                        site.resolution = "param-type"
                                        break
                                else:
                                    site.resolution = "ok"
                            if site.resolution in ("param-count", "param-type"):
                                key = (component, method, "parameters")
                                if key in known:
                                    site.resolution += " (known)"
                            if site.resolution in ("param-count", "param-type") and key not in known:
                                result.warnings.append(f"{asset}:{site.line}: {component}.{method} stored parameters do not match {site.resolution}")
                            site.effective_arguments = effective_arguments(
                                resolved.parameters, arguments, site.resolution, code, target_type
                            )
                elif component or method:
                    site.resolution = "partial"
                result.sites.append(site)

            # PullButton: its own MonoBehaviour, a GameObject callObject and
            # a scalar method name.
            if owner is not None and owner.simple == "PullButton":
                method_node = document.child("methodToCall")
                call_node = document.child("callObject")
                if method_node is None and call_node is None:
                    continue
                method = method_node.value.strip() if method_node is not None else ""
                call_reference = call_node.value if call_node is not None else ""
                call_id = unity_yaml.file_id(call_reference)
                target_path = context.path_of_gameobject(call_id) if call_id else "(none)"
                receivers: List[str] = []
                if call_id:
                    for component_doc in context.components(call_id):
                        component_type = owner_type_for(context, component_doc, guid_to_path, code)
                        if component_type is None:
                            continue
                        methods = code.find_methods(component_type, method, public_only=False)
                        for receiver in methods:
                            receivers.append(
                                f"{component_type.simple}.{receiver.name}("
                                + ", ".join(parameter.display for parameter in receiver.parameters)
                                + ")"
                            )
                receiver_types = sorted({receiver.split(".", 1)[0] for receiver in receivers})
                site = Site(
                    kind="pullbutton",
                    asset=asset,
                    line=method_node.line if method_node is not None else document.line,
                    owner_type=owner_name,
                    owner_path=context.path_of_document(document),
                    owner_id=document.file_id,
                    field="methodToCall",
                    target_ref=call_reference.strip(),
                    target_path=target_path,
                    target_component=", ".join(receiver_types) if receiver_types else "(none)",
                    target_attached="yes" if receivers else "no",
                    method=method,
                    receivers=", ".join(receivers),
                    state="active" if call_id and method else ("runtime" if method else "empty"),
                    trigger="PullButton.Activate (tap after ActivateSequence or drag)",
                    # A migrated pull button sends nothing: no receiver to find.
                    resolution="ok" if len(receivers) == 1 else ("multiple" if receivers else ("missing" if method else "")),
                )
                if len(receivers) > 1:
                    result.warnings.append(f"{asset}:{site.line}: PullButton methodToCall \"{method}\" has {len(receivers)} receivers")
                result.sites.append(site)

        # Prefab instances can override a serialized field without a mapping
        # in this file. The current data has none; report one if it appears.
        for document in context.documents:
            if document.class_id != 1001:
                continue
            modifications = document.child("m_Modifications")
            if modifications is None:
                continue
            for item in modifications.items:
                property_path = item.child_value("propertyPath")
                if property_path.startswith("methodToCall") or property_path.startswith("callObject"):
                    result.warnings.append(
                        f"{asset}:{item.line}: PrefabInstance overrides {property_path}; inventory does not merge prefab overrides"
                    )

    calls, pullbutton_reads, methodcaller_reads, warnings = scan_code(root, code)
    result.setmethod_calls = calls
    result.pullbutton_reads = pullbutton_reads
    result.methodcaller_reads = methodcaller_reads
    result.warnings.extend(warnings)

    # Read-only references from the checker/rename-tool configuration.
    reflection_path = os.path.join(root, REFLECTION_SITES)
    if os.path.isfile(reflection_path):
        with open(reflection_path, encoding="utf-8") as handle:
            for number, line in enumerate(handle, 1):
                if "PullButton.methodToCall" in line:
                    result.methodcaller_reads.append(
                        FieldRead(REFLECTION_SITES, number, "(configuration)", line.strip(), "reflection-site", "")
                    )
    return result


def summarize(inventory: Inventory) -> Dict[str, object]:
    active = [site for site in inventory.sites if site.state == "active"]
    empty = [site for site in inventory.sites if site.state == "empty"]
    runtime = [site for site in inventory.sites if site.state == "runtime"]
    partial = [site for site in inventory.sites if site.state == "partial"]
    pairs = inventory.pairs()
    return {
        "assets_scanned": len(inventory.assets),
        "assets_with_sites": len({site.asset for site in inventory.sites}),
        "sites": len(inventory.sites),
        "methodcaller_sites": sum(1 for site in inventory.sites if site.kind == "methodcaller"),
        "pullbutton_sites": sum(1 for site in inventory.sites if site.kind == "pullbutton"),
        "active": len(active),
        "empty": len(empty),
        "runtime": len(runtime),
        "partial": len(partial),
        "pairs": len(pairs),
        "call_pairs": sum(1 for pair in pairs if pair[1] or pair[2]),
        "methodcaller_pairs": sum(1 for pair in pairs if pair[0] == "methodcaller"),
        "pullbutton_pairs": sum(1 for pair in pairs if pair[0] == "pullbutton"),
        "parameter_sites": sum(1 for site in active if site.effective_arguments and not site.effective_arguments[0].startswith("(+")),
        "no_parameter_sites": sum(1 for site in active if not site.effective_arguments or site.effective_arguments[0].startswith("(+")),
        "stale_known": sum(1 for site in inventory.sites if "(known)" in site.resolution),
        "setmethod_calls": len(inventory.setmethod_calls),
        "setmethod_names": sum(len(call.names) for call in inventory.setmethod_calls),
        "pullbutton_reads": sum(1 for read in inventory.pullbutton_reads if read.kind == "read"),
        "warnings": len(inventory.warnings),
    }


def text_report(inventory: Inventory) -> str:
    summary = summarize(inventory)
    lines: List[str] = []
    lines.append("MethodCaller / PullButton inventory")
    lines.append("=" * 36)
    lines.append("")
    lines.append("Generated by tools/analysis/methodcaller_inventory.py; do not edit by hand.")
    lines.append("Regenerate: python3 tools/analysis/methodcaller_inventory.py --text tools/analysis/methodcaller-inventory.txt")
    lines.append("")
    lines.append(f"Assets scanned:          {summary['assets_scanned']} (.prefab, .unity, .asset under Assets; Tests/Fixtures skipped)")
    lines.append(f"Assets with sites:       {summary['assets_with_sites']}")
    lines.append(f"Sites:                   {summary['sites']} ({summary['methodcaller_sites']} MethodCaller, {summary['pullbutton_sites']} PullButton)")
    lines.append(f"  active                 {summary['active']}")
    lines.append(f"  empty                  {summary['empty']}")
    lines.append(f"  runtime (null target)  {summary['runtime']}")
    lines.append(f"  partial                {summary['partial']}")
    lines.append(f"Distinct (component, method) pairs: {summary['pairs']} serialized ({summary['call_pairs']} carry a call, {summary['pairs'] - summary['call_pairs']} empty slot shape)")
    lines.append(f"  MethodCaller pairs:    {summary['methodcaller_pairs']}")
    lines.append(f"  PullButton pairs:      {summary['pullbutton_pairs']}")
    lines.append(f"Active sites with parameters: {summary['parameter_sites']}, without: {summary['no_parameter_sites']}")
    lines.append(f"Known stale parameter entries: {summary['stale_known']}")
    lines.append(f"Code MethodCaller.SetMethod call sites: {summary['setmethod_calls']} ({summary['setmethod_names']} method names)")
    lines.append(f"PullButton.methodToCall code reads: {summary['pullbutton_reads']}")
    lines.append(f"Warnings:                {summary['warnings']}")
    lines.append("")

    lines.append("Notable cases")
    lines.append("-------------")
    runtime = [site for site in inventory.sites if site.state == "runtime"]
    if runtime:
        lines.append(f"{len(runtime)} slots have no target object. MethodCaller.Call returns before invoking them, so they do nothing today:")
        for site in runtime:
            lines.append(f"  {site.asset}:{site.line}  {site.target_component}.{site.method}  (owner {site.owner_path})")
    missing = [site for site in inventory.sites if site.state == "active" and site.target_attached == "no"]
    if missing:
        lines.append(f"{len(missing)} active targets do not have the named component attached; a press logs an error and then throws NullReferenceException today:")
        for site in missing:
            lines.append(f"  {site.asset}:{site.line}  {site.target_component}.{site.method}  (target {site.target_path})")
    stale = [site for site in inventory.sites if "(known)" in site.resolution]
    if stale:
        by_pair: Dict[Tuple[str, str], List[Site]] = defaultdict(list)
        for site in stale:
            by_pair[(site.target_component, site.method)].append(site)
        lines.append(f"{len(stale)} sites have known stale parameters (MethodCaller.PrepareCall drops the extras):")
        for (component, method), sites in sorted(by_pair.items()):
            site = sites[0]
            lines.append(
                f"  {component}.{method}: {len(sites)} site(s), stored {site.argument_kinds}, "
                f"effective {'|'.join(site.effective_arguments) or 'none'}"
            )
    if not runtime and not missing and not stale:
        lines.append("(none)")
    lines.append("")

    lines.append("Assets")
    lines.append("------")
    per_asset: Dict[str, Counter] = defaultdict(Counter)
    for site in inventory.sites:
        per_asset[site.asset][site.state] += 1
        per_asset[site.asset][site.kind] += 1
    for asset in sorted(per_asset):
        counts = per_asset[asset]
        lines.append(
            f"{asset}\tmethodcaller={counts['methodcaller']} pullbutton={counts['pullbutton']} "
            f"active={counts['active']} empty={counts['empty']} runtime={counts['runtime']} partial={counts['partial']}"
        )
    lines.append("")

    lines.append("Pairs")
    lines.append("-----")
    lines.append("kind\tcomponent\tmethod\tsites\tassets\targument kinds\tresolutions")
    resolutions: Dict[Tuple[str, str, str], Counter] = defaultdict(Counter)
    for site in inventory.sites:
        resolutions[(site.kind, site.target_component, site.method)][site.resolution] += 1
    for kind, component, method, sites, assets in inventory.pairs():
        kinds = sorted({site.argument_kinds for site in inventory.sites if (site.kind, site.target_component, site.method) == (kind, component, method)})
        states = ", ".join(f"{name}={count}" for name, count in sorted(resolutions[(kind, component, method)].items()))
        lines.append(f"{kind}\t{component}\t{method}\t{sites}\t{assets}\t{','.join(kinds)}\t{states}")
    lines.append("")

    lines.append("Sites")
    lines.append("-----")
    lines.append("state\tasset:line\towner\towner path\tfield\ttarget path\ttarget component(receiver)\tattached\tmethod\targs\tvalues\teffective\tresolution\ttrigger\tevent")
    for site in sorted(inventory.sites, key=lambda item: (item.asset, item.line, item.kind)):
        lines.append(
            "\t".join(
                [
                    site.state,
                    f"{site.asset}:{site.line}",
                    site.owner_type,
                    site.owner_path,
                    site.field,
                    site.target_path,
                    site.target_component + (f"({site.receivers})" if site.receivers else ""),
                    site.target_attached,
                    site.method,
                    site.argument_kinds,
                    site.argument_values,
                    site.effective_values,
                    site.resolution,
                    site.trigger,
                    site.event_type or "-",
                ]
            )
        )
    lines.append("")

    lines.append("MethodCaller.SetMethod calls")
    lines.append("----------------------------")
    lines.append("asset:line\tcontaining\treceiver\ttarget\ttarget type\tmethod name\targs\targ count\tname kind")
    for call in sorted(inventory.setmethod_calls, key=lambda item: (item.asset, item.line)):
        lines.append(
            "\t".join(
                [
                    f"{call.asset}:{call.line}",
                    call.containing,
                    call.receiver,
                    call.target,
                    call.target_type or "?",
                    ", ".join(call.names) or call.name_expression,
                    call.arguments,
                    str(call.argument_count),
                    "nameof" if call.uses_nameof else "string",
                ]
            )
        )
    lines.append("")

    lines.append("PullButton.methodToCall reads")
    lines.append("-----------------------------")
    lines.append("asset:line\tcontaining\tkind\texpression")
    for read in sorted(inventory.pullbutton_reads, key=lambda item: (item.asset, item.line, item.kind)):
        lines.append(f"{read.asset}:{read.line}\t{read.containing}\t{read.kind}\t{read.expression}")
    lines.append("")

    lines.append("Other MethodCaller code reads")
    lines.append("-----------------------------")
    lines.append("asset:line\tcontaining\tkind\texpression")
    for read in sorted(inventory.methodcaller_reads, key=lambda item: (item.asset, item.line, item.kind)):
        lines.append(f"{read.asset}:{read.line}\t{read.containing}\t{read.kind}\t{read.expression}")
    lines.append("")

    lines.append("Warnings")
    lines.append("--------")
    for warning in inventory.warnings:
        lines.append(warning)
    if not inventory.warnings:
        lines.append("(none)")
    lines.append("")
    return "\n".join(lines)


def json_report(inventory: Inventory) -> str:
    payload = {
        "summary": summarize(inventory),
        "assets": inventory.assets,
        "sites": [asdict(site) for site in inventory.sites],
        "pairs": [
            {
                "kind": kind,
                "component": component,
                "method": method,
                "sites": sites,
                "assets": assets,
            }
            for kind, component, method, sites, assets in inventory.pairs()
        ],
        "setmethod_calls": [asdict(call) for call in inventory.setmethod_calls],
        "pullbutton_reads": [asdict(read) for read in inventory.pullbutton_reads],
        "methodcaller_reads": [asdict(read) for read in inventory.methodcaller_reads],
        "warnings": inventory.warnings,
    }
    return json.dumps(payload, indent=2, sort_keys=False) + "\n"


def strict_problems(inventory: Inventory) -> List[str]:
    problems: List[str] = []
    for site in inventory.sites:
        if site.state == "runtime":
            problems.append(f"{site.asset}:{site.line}: {site.target_component}.{site.method} has no target object (runtime-wired or dead)")
        if site.state == "partial":
            problems.append(f"{site.asset}:{site.line}: partial MethodCaller slot")
        if site.resolution.startswith("method-missing"):
            problems.append(f"{site.asset}:{site.line}: {site.target_component}.{site.method} is missing")
        if site.resolution.startswith("component-missing"):
            problems.append(f"{site.asset}:{site.line}: component {site.target_component} is missing")
        if site.resolution.startswith("ambiguous"):
            problems.append(f"{site.asset}:{site.line}: {site.target_component}.{site.method} is ambiguous")
        if site.resolution == "param-count" or site.resolution == "param-type":
            problems.append(f"{site.asset}:{site.line}: {site.target_component}.{site.method} has a parameter mismatch")
        if site.target_attached == "no" and site.state == "active":
            problems.append(f"{site.asset}:{site.line}: target {site.target_component} is not attached to {site.target_path}")
        if site.kind == "pullbutton" and site.resolution in ("multiple", "missing"):
            problems.append(f"{site.asset}:{site.line}: PullButton methodToCall has {site.resolution} receivers")
    for call in inventory.setmethod_calls:
        if not call.uses_nameof:
            problems.append(f"{call.asset}:{call.line}: SetMethod name is not nameof")
    return problems


@dataclass
class PressActionInfo:
    """A PressAction subclass as its source declares it."""

    declaration: csharp_index.TypeDeclaration
    target: Optional[csharp_index.TypeDeclaration]
    # Kind member name -> number, or None for an action without a Kind.
    kinds: Optional[Dict[str, int]]
    # The methods Invoke calls on m_target.
    calls: List[str]
    # The fields each called method is passed, in parameter order.
    arguments: Dict[str, List[str]] = field(default_factory=dict)
    # The type each field declares, as the source writes it.
    field_types: Dict[str, str] = field(default_factory=dict)


def press_actions(code: csharp_index.CodeIndex) -> List[PressActionInfo]:
    """Every PressAction subclass with its m_target type, Kind and calls.

    Read from tokens (comments and strings are skipped by the tokenizer).
    namecheck (PressActionChecks) enforces the shape this relies on: a
    serialized ``m_target``, and a ``case Kind.X:`` that calls
    ``m_target.X``.
    """
    result: List[PressActionInfo] = []
    for declaration in code.types:
        if declaration.kind != "class" or declaration.simple == "PressAction" or not code.is_a(declaration, "PressAction"):
            continue
        tokens = code.sources[declaration.path].tokens
        body = range(declaration.body_start + 1, declaration.body_end)
        target = None
        calls: List[str] = []
        arguments: Dict[str, List[str]] = {}
        field_types: Dict[str, str] = {}
        for index in body:
            text = tokens[index].text
            # A field declaration `Type m_name;` or `Outer.Type m_name;` (the
            # actions' fields have simple or nested type names; namecheck
            # requires them to be serialized).
            if text.startswith("m_") and tokens[index + 1].text == ";" and tokens[index - 1].kind == "id":
                start = index - 1
                while tokens[start - 1].text == "." and tokens[start - 2].kind == "id":
                    start -= 2
                if tokens[start - 1].text in ("private", "protected", "internal", "public", "readonly"):
                    field_types[text] = "".join(token.text for token in tokens[start:index])
            if text == "m_target" and tokens[index + 1].text == ";" and tokens[index - 1].kind == "id":
                target = code.resolve_type(tokens[index - 1].text, declaration)
            if text == "m_target" and tokens[index + 1].text == "." and tokens[index + 3].text == "(":
                calls.append(tokens[index + 2].text)
                # namecheck allows only the action's own fields as arguments,
                # so the identifiers up to the closing parenthesis are them.
                passed: List[str] = []
                cursor = index + 4
                while cursor < declaration.body_end and tokens[cursor].text != ")":
                    if tokens[cursor].kind == "id":
                        passed.append(tokens[cursor].text)
                    cursor += 1
                arguments[tokens[index + 2].text] = passed
        kinds: Optional[Dict[str, int]] = None
        for nested in code.types:
            if nested.kind == "enum" and nested.simple == "Kind" and nested.parent == declaration.full:
                kinds = enum_values(code, nested)
        result.append(PressActionInfo(declaration, target, kinds, calls, arguments, field_types))
    return result


def enum_values(code: csharp_index.CodeIndex, declaration: csharp_index.TypeDeclaration) -> Dict[str, int]:
    """Member name -> number of an enum, read from its tokens.

    A member is the previous number plus one unless it is given a literal
    number; the enums read here (the actions' Kinds, an argument's enum such
    as URLManager.LinkType) use no other initializer, and a member given one
    is left out, so a lookup of it fails rather than guessing its number.
    """
    tokens = code.sources[declaration.path].tokens
    values: Dict[str, int] = {}
    value: Optional[int] = 0
    index = declaration.body_start + 1
    while index < declaration.body_end:
        if tokens[index].kind == "id":
            name = tokens[index].text
            if tokens[index + 1].text == "=":
                literal = tokens[index + 2].kind == "number" and tokens[index + 3].text in (",", "}")
                value = int(tokens[index + 2].text, 0) if literal else None
            if value is not None:
                values[name] = value
                value += 1
            while index < declaration.body_end and tokens[index].text != ",":
                index += 1
        index += 1
    return values


def _enum_parse(values: Dict[str, int], text: str) -> Optional[int]:
    """The number Enum.Parse(type, text) returns for an int enum, or None when it throws.

    Enum.Parse trims the text and reads it as a number when it starts with
    a digit or a sign, otherwise as a member name (case-sensitive). The
    number is an optional sign and ASCII digits only, as Int32.Parse with
    NumberStyles.AllowLeadingSign reads it (Python's int would also take
    "1_0" and other scripts' digits), within the int range (an
    OverflowException otherwise). Names joined by commas (flags) are not
    read here, so such text is None too.
    """
    stripped = text.strip()
    if not stripped:
        return None
    if stripped[0] in "0123456789+-":
        digits = stripped[1:] if stripped[0] in "+-" else stripped
        if not digits or any(char not in "0123456789" for char in digits):
            return None
        number = int(stripped, 10)
        return number if -(2 ** 31) <= number < 2 ** 31 else None
    return values.get(stripped)


def expected_action(
    code: csharp_index.CodeIndex, actions: List[PressActionInfo], component: str, method: str
) -> Tuple[Optional[PressActionInfo], int, str]:
    """The action and kind (-1 without a Kind) that replace ``component.method``.

    The action is the one whose m_target can hold the component and that
    calls the method: by a Kind member named after it, or as its only call.
    When several can, the one whose m_target type is nearest the component's
    own: MethodCaller found the method on the component's type, so it found a
    method that hides a base one with ``new``, and only a call through the
    nearest type reaches it (PurchaseProductConfirmDialog.Close is not
    TextDialog.Close). Returns (None, -1, reason) when no single action does.
    """
    declarations = code.by_simple.get(component, [])
    if len(declarations) != 1:
        return None, -1, f"{len(declarations)} classes are called {component}"
    chain = [item.full for item in code.base_chain(declarations[0])]
    found = []
    for action in actions:
        if action.target is None or action.target.full not in chain:
            continue
        distance = chain.index(action.target.full)
        if action.kinds is not None:
            if method in action.kinds and method in action.calls:
                found.append((distance, action, action.kinds[method]))
        elif action.calls == [method]:
            found.append((distance, action, -1))
    nearest = [item for item in found if item[0] == min((item[0] for item in found), default=0)]
    if len(nearest) != 1:
        return None, -1, f"{len(nearest)} actions call {component}.{method} through the nearest m_target type"
    # A method declared below the action's m_target type is out of reach of
    # its call when it hides rather than overrides; no action needs to reach
    # an override that way, so either is refused.
    declared = [item.owner for item in code.find_methods(declarations[0], method)]
    if any(owner in chain[: nearest[0][0]] for owner in declared):
        return None, -1, f"{component}.{method} is declared below {nearest[0][1].declaration.simple}.m_target's type"
    return nearest[0][1], nearest[0][2], ""


def _stem(guid_to_path: Dict[str, str], guid: Optional[str]) -> str:
    path = guid_to_path.get(guid or "", "")
    return os.path.splitext(os.path.basename(path))[0]


def _base_documents(root: str, base: str, asset: str) -> Optional[List[unity_yaml.Document]]:
    result = subprocess.run(
        ["git", "-C", root, "show", f"{base}:{asset}"], capture_output=True, text=True, encoding="utf-8"
    )
    if result.returncode != 0:
        return None
    return unity_yaml.parse_text(result.stdout, f"{base}:{asset}")


MIGRATED_LIST = "tools/namecheck/migrated-press-actions.txt"


def _migrated_list(text: str) -> set:
    return {line.strip() for line in text.splitlines() if line.strip() and not line.strip().startswith("#")}


def _site_count(documents: List[unity_yaml.Document]) -> int:
    return sum(
        1
        for document in documents
        for _, node in find_methodcaller_mappings(document)
        if node.child_value("m_targetComponent").strip()
        or node.child_value("m_methodToInvoke").strip()
        or unity_yaml.file_id(node.child_value("m_targetObject"))
    ) + sum(1 for document in documents if _pull_call(document) is not None)


def _pull_call(document: unity_yaml.Document) -> Optional[Tuple[int, str]]:
    """A PullButton's (callObject, methodToCall) when either is set, else None.

    A PullButton stores methodToCall as a scalar, where a Button's
    methodToCall is a MethodCaller mapping; that tells the two apart without
    the script.
    """
    method = document.child("methodToCall")
    if method is None or method.children:
        return None
    call_object = unity_yaml.file_id(document.child_value("callObject"))
    name = method.value.strip()
    return (call_object, name) if call_object or name else None


def _pull_receivers(
    by_id: Dict[int, unity_yaml.Document],
    gameobject_id: int,
    method: str,
    guid_to_path: Dict[str, str],
    code: csharp_index.CodeIndex,
) -> List[Tuple[int, csharp_index.TypeDeclaration]]:
    """The components SendMessage(method) reached on a GameObject.

    Every script component whose class, or a base class, declares a method
    of that name, of any access: SendMessage calls each of them.
    """
    gameobject = by_id.get(gameobject_id)
    items = gameobject.child("m_Component") if gameobject is not None else None
    found: List[Tuple[int, csharp_index.TypeDeclaration]] = []
    for item in items.items if items is not None else []:
        component = by_id.get(unity_yaml.file_id((item.child("component") or item).value))
        guid = script_guid(component) if component is not None else None
        declaration = code.primary_type(guid_to_path[guid]) if guid in guid_to_path else None
        if declaration is not None and code.find_methods(declaration, method, public_only=False):
            found.append((component.file_id, declaration))
    return found


def _scalar(canonical: str, value: str) -> Optional[str]:
    """A string, int or bool value as the manifest writes it; None for another type."""
    if canonical == "System.String":
        return value
    if canonical == "System.Int32":
        return str(int(value.strip() or "0"))
    if canonical == "System.Boolean":
        return "true" if value.strip() in ("1", "True", "true") else "false"
    return None


def _component_by_name(
    by_id: Dict[int, unity_yaml.Document],
    gameobject_id: int,
    name: str,
    guid_to_path: Dict[str, str],
    code: csharp_index.CodeIndex,
) -> Tuple[int, Optional[csharp_index.TypeDeclaration]]:
    """The component GameObject.GetComponent(name) returns, and its class.

    The first component, in the GameObject's order, whose script class is
    called ``name`` or derives from a class called that: GetMoreScrapPopup's
    TextDialog is a GetMoreScrapDialog.
    """
    gameobject = by_id.get(gameobject_id)
    items = gameobject.child("m_Component") if gameobject is not None else None
    for item in items.items if items is not None else []:
        component = by_id.get(unity_yaml.file_id((item.child("component") or item).value))
        guid = script_guid(component) if component is not None else None
        declaration = code.primary_type(guid_to_path[guid]) if guid in guid_to_path else None
        if declaration is not None and code.is_a(declaration, name):
            return component.file_id, declaration
    return 0, None


def _argument_problems(
    code: csharp_index.CodeIndex,
    action_info: PressActionInfo,
    component: str,
    method: str,
    old_caller: unity_yaml.Node,
    action: unity_yaml.Document,
    manifest_arguments: List[str],
    manifest_fields: Optional[List[str]] = None,
) -> List[str]:
    """The action's argument fields against what PrepareCall passed at base.

    The fields are the ones Invoke passes to the method, read from the
    action's source; the values are the stored entries at base as
    MethodCaller.GetParameters reads them (the value field of the parameter's
    type, a default for a missing entry, extra entries dropped). A stored
    entry of another type is a problem, as MethodCallerMigration refuses it.

    Values alone cannot tell two arguments of one type apart when they are
    equal, so each position is also matched by identity: the field Invoke
    passes at a position must declare the parameter's type and be the field
    the migration wrote that position to (the manifest's ArgumentFields, from
    MethodCallerMigration's mapping), and where another parameter has the
    same type, a stored entry's parameter name, which GetParameters wrote
    from the method when the data was saved, must be the name of the
    parameter at its position now.
    """
    declarations = code.by_simple.get(component, [])
    methods = code.find_methods(declarations[0], method) if len(declarations) == 1 else []
    if len(methods) != 1:
        return [f"{component}.{method} resolves to {len(methods)} methods"]
    parameters = methods[0].parameters
    fields = action_info.arguments.get(method, [])
    if len(fields) != len(parameters):
        return [f"{action_info.declaration.simple} passes {len(fields)} field(s) to {method}, which takes {len(parameters)}"]
    stored = argument_list(old_caller.child("m_parameters"))
    problems: List[str] = []
    if parameters and manifest_fields is None:
        problems.append(f"the manifest has no ArgumentFields for {method}'s {len(parameters)} parameter(s)")
    elif parameters and manifest_fields != fields:
        problems.append(
            f"{action_info.declaration.simple}.Invoke passes {fields} to {method}, but the migration wrote its arguments to {manifest_fields}"
        )
    expected: List[str] = []
    for index, (name, parameter) in enumerate(zip(fields, parameters)):
        declared = action_info.field_types.get(name)
        if declared is not None and not _same_declared_type(code, declared, action_info.declaration, parameter, declarations[0]):
            problems.append(f"{name} is a {declared}; {method}'s parameter {index} is a {parameter.display}")
        if index < len(stored):
            if not same_type(stored[index].type_name, parameter, code, declarations[0]):
                problems.append(f"stored parameter {index} is a {stored[index].type_name}, {method} takes a {parameter.canonical}")
                continue
            # GetParameters takes a stored entry by position and only
            # rewrites its name, so the saved name tells positions apart
            # only where another parameter has the same type (two fields
            # swapped). A lone parameter of its type can keep a stale name:
            # the workshop's CollectReward button stores its bool as
            # "playAnimation", ResetScrap's parameter, since Rovio's data.
            same_type_parameters = sum(1 for other in parameters if other.canonical == parameter.canonical)
            if same_type_parameters > 1 and stored[index].name and parameter.name and stored[index].name != parameter.name:
                problems.append(f"stored parameter {index} was saved for {stored[index].name!r}; {method}'s parameter {index} is {parameter.name!r}")
            raw = {"System.Int32": stored[index].int_value, "System.Boolean": stored[index].bool_value}.get(parameter.canonical, stored[index].string_value)
        else:
            raw = ""
        enum = code.resolve_type(parameter.display, declarations[0])
        if enum is not None and enum.kind == "enum":
            # CreateParameterObjects passes Enum.Parse of the stored text;
            # Unity writes the action's enum field as its number.
            number = _enum_parse(enum_values(code, enum), raw)
            if number is None:
                problems.append(f"stored parameter {index} of {method} is {raw!r}, which Enum.Parse cannot read as a {enum.full}")
                continue
            value = str(number)
            expected.append(value)
            node = action.child(name)
            if node is None:
                problems.append(f"the action has no {name}; {method}'s parameter {index} is {value!r}")
            elif node.value.strip() != value:
                problems.append(f"{name} is {node.value!r}; {method}'s parameter {index} was {value!r} at base")
            continue
        value = _scalar(parameter.canonical, raw)
        if value is None:
            problems.append(f"parameter {index} of {method} is a {parameter.canonical}; only string, int, bool and enum are checked")
            continue
        expected.append(value)
        node = action.child(name)
        if node is None:
            problems.append(f"the action has no {name}; {method}'s parameter {index} is {value!r}")
        elif _scalar(parameter.canonical, node.value) != value:
            problems.append(f"{name} is {node.value!r}; {method}'s parameter {index} was {value!r} at base")
    if not problems and manifest_arguments != expected:
        problems.append(f"the manifest says arguments {manifest_arguments}; {method} was passed {expected}")
    return problems


def _same_declared_type(
    code: csharp_index.CodeIndex,
    field_type: str,
    field_context: csharp_index.TypeDeclaration,
    parameter: csharp_index.Parameter,
    parameter_context: csharp_index.TypeDeclaration,
) -> bool:
    """Whether a field's declared type is the parameter's, as written in two files."""
    if csharp_index.canonical_type(field_type) == parameter.canonical:
        return True
    left = code.resolve_type(field_type, field_context)
    right = code.resolve_type(parameter.display, parameter_context)
    return left is not None and right is not None and left.full == right.full


def verify_manifest(root: str, manifest_path: str, base: str = "HEAD") -> List[str]:
    """Problems with a MethodCallerMigration manifest, read from the YAML alone.

    For each site: the button (same fileID before and after) had the stored
    component and method at ``base`` and has an empty MethodCaller now; a
    migrated site's m_action is on the button's GameObject and is the action
    the old pair maps to in the action classes' source (expected_action), with
    the Kind number of the old method; its m_target is a component of the
    class the MethodCaller named, on the GameObject the MethodCaller targeted.
    The manifest has to agree, but is never the source of what is expected.
    Every site with a target or a name at ``base`` is in the manifest, every
    asset that lost sites since ``base`` or that the migrated list gained is
    in it, and no migrated asset has a MethodCaller name left.
    """
    with open(manifest_path, encoding="utf-8-sig") as handle:
        manifest = json.load(handle)
    guid_to_path, _ = unity_yaml.build_guid_index(root)
    scripts = [
        os.path.relpath(os.path.join(directory, name), root)
        for directory, _, names in os.walk(os.path.join(root, "Assets", "Scripts"))
        for name in names
        if name.endswith(".cs")
    ]
    code = csharp_index.CodeIndex(root, scripts)
    actions = press_actions(code)
    problems: List[str] = []
    sites = manifest.get("Sites", [])
    if not sites:
        problems.append(f"{manifest_path}: no sites")
    by_asset: Dict[str, List[dict]] = defaultdict(list)
    for entry in sites:
        by_asset[entry["Asset"]].append(entry)

    # An asset the migration changed must be in the manifest: one that lost
    # MethodCaller sites since base, or that the migrated list gained.
    changed = subprocess.run(
        ["git", "-C", root, "diff", "--name-only", base, "--", "Assets"], capture_output=True, text=True, encoding="utf-8"
    )
    if changed.returncode != 0:
        problems.append(f"git diff {base} failed: {changed.stderr.strip()}")
    for asset in sorted(set(changed.stdout.split()) - set(by_asset)):
        if not asset.endswith(ASSET_EXTENSIONS):
            continue
        before = _base_documents(root, base, asset)
        if before is None or not os.path.isfile(os.path.join(root, asset)):
            continue
        if _site_count(before) > _site_count(unity_yaml.parse_file(os.path.join(root, asset))):
            problems.append(f"{asset}: lost MethodCaller sites since {base} but is not in the manifest")
    listed_now: set = set()
    if os.path.isfile(os.path.join(root, MIGRATED_LIST)):
        with open(os.path.join(root, MIGRATED_LIST), encoding="utf-8") as handle:
            listed_now = _migrated_list(handle.read())
    listed_before = subprocess.run(
        ["git", "-C", root, "show", f"{base}:{MIGRATED_LIST}"], capture_output=True, text=True, encoding="utf-8"
    )
    newly_listed = listed_now - (_migrated_list(listed_before.stdout) if listed_before.returncode == 0 else set())
    for asset in sorted(newly_listed - set(by_asset)):
        problems.append(f"{asset}: {MIGRATED_LIST} lists it as migrated but the manifest has no site of it")
    for asset in sorted(set(by_asset) - listed_now):
        problems.append(f"{asset}: in the manifest but not in {MIGRATED_LIST}")
    for asset, entries in sorted(by_asset.items()):
        context = AssetContext(os.path.join(root, asset))
        before = _base_documents(root, base, asset)
        if before is None:
            problems.append(f"{asset}: not in {base}")
            continue
        old_by_id = unity_yaml.document_by_id(before)
        old_sites = {
            document.file_id
            for document in before
            for _, node in find_methodcaller_mappings(document)
            if node.child_value("m_targetComponent").strip()
            or node.child_value("m_methodToInvoke").strip()
            or unity_yaml.file_id(node.child_value("m_targetObject"))
        } | {document.file_id for document in before if _pull_call(document) is not None}
        listed = {entry["OwnerFileId"] for entry in entries}
        for missing in sorted(old_sites - listed):
            problems.append(f"{asset}: the MethodCaller of {missing} at {base} is not in the manifest")
        for entry in entries:
            where = f"{asset} {entry['Owner']}"
            owner = context.document(entry["OwnerFileId"])
            old_owner = old_by_id.get(entry["OwnerFileId"])
            if owner is None or old_owner is None:
                problems.append(f"{where}: button {entry['OwnerFileId']} is not in the asset now and at {base}")
                continue
            if context.path_of_document(owner) != "/" + entry["Owner"]:
                problems.append(f"{where}: button {entry['OwnerFileId']} is at {context.path_of_document(owner)}")
            if entry.get("Caller") == "PullButton":
                problems.extend(
                    f"{where}: {problem}"
                    for problem in _pull_problems(code, actions, guid_to_path, context, old_by_id, owner, old_owner, entry, base)
                )
                continue
            old_caller = old_owner.child("methodToCall")
            caller = owner.child("methodToCall")
            if old_caller is None or caller is None:
                problems.append(f"{where}: the button has no methodToCall")
                continue
            old_target = unity_yaml.file_id(old_caller.child_value("m_targetObject"))
            old_component = old_caller.child_value("m_targetComponent").strip()
            old_method = old_caller.child_value("m_methodToInvoke").strip()
            if (old_component, old_method) != (entry["Component"], entry["Method"]):
                problems.append(f"{where}: the manifest says {entry['Component']}.{entry['Method']}, {base} has {old_component}.{old_method}")
            if (
                caller.child_value("m_targetComponent").strip()
                or caller.child_value("m_methodToInvoke").strip()
                or unity_yaml.file_id(caller.child_value("m_targetObject"))
                or argument_list(caller.child("m_parameters"))
            ):
                problems.append(f"{where}: the MethodCaller is not empty")
            action_id = unity_yaml.file_id(owner.child_value("m_action"))
            if entry["State"] == "cleared":
                if old_target:
                    problems.append(f"{where}: cleared, but it had a target object at {base}")
                if action_id:
                    problems.append(f"{where}: cleared, but it has an action")
                continue
            if entry["State"] != "migrated":
                problems.append(f"{where}: unknown state {entry['State']}")
                continue
            found_id, found_type = _component_by_name(old_by_id, old_target, old_component, guid_to_path, code)
            if found_type is None:
                problems.append(f"{where}: at {base}, the GameObject {old_target} has no {old_component}, nor a subclass of it")
                continue
            expected, expected_kind, reason = expected_action(code, actions, found_type.simple, old_method)
            if expected is None:
                problems.append(f"{where}: {old_component}.{old_method} at {base} (a {found_type.simple}) maps to no action: {reason}")
                continue
            action = context.document(action_id)
            if action_id != entry["ActionFileId"] or action is None:
                problems.append(f"{where}: m_action is {action_id}, the manifest says {entry['ActionFileId']}")
                continue
            if script_guid(action) != entry["ActionScriptGuid"] or _stem(guid_to_path, script_guid(action)) != entry["ActionType"].rsplit(".", 1)[-1]:
                problems.append(f"{where}: the action's script is not {entry['ActionType']}")
            if _stem(guid_to_path, script_guid(action)) != expected.declaration.simple:
                problems.append(f"{where}: the action is a {_stem(guid_to_path, script_guid(action)) or '?'}; {old_component}.{old_method} maps to {expected.declaration.simple}")
            if unity_yaml.file_id(action.child_value("m_GameObject")) != unity_yaml.file_id(owner.child_value("m_GameObject")):
                problems.append(f"{where}: the action is not on the button's GameObject")
            target_id = unity_yaml.file_id(action.child_value("m_target"))
            target = context.document(target_id)
            if target_id != entry["TargetFileId"] or target is None:
                problems.append(f"{where}: m_target is {target_id}, the manifest says {entry['TargetFileId']}")
            elif target_id != found_id:
                problems.append(
                    f"{where}: m_target is {target_id}, a {_stem(guid_to_path, script_guid(target)) or '?'}; GetComponent(\"{old_component}\") "
                    f"on the GameObject the MethodCaller targeted finds {found_id}, a {found_type.simple}"
                )
            kind = action.child("m_kind")
            stored_kind = kind.value.strip() if kind is not None else None
            if entry["Kind"] != expected_kind:
                problems.append(f"{where}: the manifest says kind {entry['Kind']}; {old_component}.{old_method} maps to {expected_kind}")
            if expected_kind >= 0 and stored_kind != str(expected_kind):
                problems.append(f"{where}: m_kind is {stored_kind or 'missing'}; {old_component}.{old_method} maps to {expected_kind}")
            if expected_kind < 0 and kind is not None:
                problems.append(f"{where}: the action has an m_kind, but {expected.declaration.simple} has no Kind")
            problems.extend(
                f"{where}: {problem}"
                for problem in _argument_problems(
                    code, expected, found_type.simple, old_method, old_caller, action, entry.get("Arguments", []), entry.get("ArgumentFields")
                )
            )
        for document in context.documents:
            for _, node in find_methodcaller_mappings(document):
                if node.child_value("m_targetComponent").strip() or node.child_value("m_methodToInvoke").strip():
                    problems.append(f"{asset}:{node.line}: a MethodCaller name is left after the migration")
            if _pull_call(document) is not None:
                problems.append(f"{asset}:{document.line}: a PullButton methodToCall or callObject is left after the migration")
    return problems


def _pull_problems(
    code: csharp_index.CodeIndex,
    actions: List[PressActionInfo],
    guid_to_path: Dict[str, str],
    context: "AssetContext",
    old_by_id: Dict[int, unity_yaml.Document],
    owner: unity_yaml.Document,
    old_owner: unity_yaml.Document,
    entry: dict,
    base: str,
) -> List[str]:
    """A migrated PullButton against what Activate's SendMessage reached at base.

    At base, methodToCall went to every component of callObject with a method
    of that name; the migration takes one receiver with one public method
    without parameters. Now methodToCall and callObject are empty and m_action
    is the action that receiver's class and the method map to, on the pull
    button's GameObject, with that receiver as m_target.
    """
    problems: List[str] = []
    old_call = _pull_call(old_owner)
    if old_call is None:
        return [f"the pull button sent nothing at {base}"]
    old_target, old_method = old_call
    if _pull_call(owner) is not None:
        problems.append("the pull button still has a methodToCall or a callObject")
    if old_method != entry["Method"]:
        problems.append(f"the manifest says {entry['Method']}, {base} has {old_method}")
    action_id = unity_yaml.file_id(owner.child_value("m_action"))
    if entry["State"] == "cleared":
        if old_target:
            problems.append(f"cleared, but it had a callObject at {base}")
        if action_id:
            problems.append("cleared, but it has an action")
        return problems
    receivers = _pull_receivers(old_by_id, old_target, old_method, guid_to_path, code)
    if len(receivers) != 1:
        return problems + [f"{old_method} had {len(receivers)} receivers at {base}; the migration takes one"]
    receiver_id, receiver_type = receivers[0]
    if receiver_type.simple != entry["Component"]:
        problems.append(f"the manifest says {entry['Component']}, the receiver at {base} is a {receiver_type.simple}")
    public = code.find_methods(receiver_type, old_method)
    if len(public) != 1 or public[0].parameters or len(code.find_methods(receiver_type, old_method, public_only=False)) != 1:
        problems.append(f"{receiver_type.simple}.{old_method} is not one public method without parameters")
    expected, expected_kind, reason = expected_action(code, actions, receiver_type.simple, old_method)
    if expected is None:
        return problems + [f"{receiver_type.simple}.{old_method} maps to no action: {reason}"]
    action = context.document(action_id)
    if action_id != entry["ActionFileId"] or action is None:
        return problems + [f"m_action is {action_id}, the manifest says {entry['ActionFileId']}"]
    stem = _stem(guid_to_path, script_guid(action))
    if script_guid(action) != entry["ActionScriptGuid"] or stem != entry["ActionType"].rsplit(".", 1)[-1]:
        problems.append(f"the action's script is not {entry['ActionType']}")
    if stem != expected.declaration.simple:
        problems.append(f"the action is a {stem or '?'}; {receiver_type.simple}.{old_method} maps to {expected.declaration.simple}")
    if unity_yaml.file_id(action.child_value("m_GameObject")) != unity_yaml.file_id(owner.child_value("m_GameObject")):
        problems.append("the action is not on the pull button's GameObject")
    target_id = unity_yaml.file_id(action.child_value("m_target"))
    if target_id != entry["TargetFileId"]:
        problems.append(f"m_target is {target_id}, the manifest says {entry['TargetFileId']}")
    elif target_id != receiver_id:
        problems.append(f"m_target is {target_id}; {old_method} was received by {receiver_id}, a {receiver_type.simple}")
    kind = action.child("m_kind")
    stored_kind = kind.value.strip() if kind is not None else None
    if entry["Kind"] != expected_kind:
        problems.append(f"the manifest says kind {entry['Kind']}; {receiver_type.simple}.{old_method} maps to {expected_kind}")
    if expected_kind >= 0 and stored_kind != str(expected_kind):
        problems.append(f"m_kind is {stored_kind or 'missing'}; {receiver_type.simple}.{old_method} maps to {expected_kind}")
    if expected_kind < 0 and kind is not None:
        problems.append(f"the action has an m_kind, but {expected.declaration.simple} has no Kind")
    if expected.arguments.get(old_method) or entry.get("Arguments"):
        problems.append(f"{old_method} takes no arguments, but the action or the manifest passes some")
    return problems


def main(argv: Optional[Sequence[str]] = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--root", default=ROOT, help="repository root (default: the checkout this file is in)")
    parser.add_argument("--json", metavar="PATH", help="write the machine-readable inventory to PATH")
    parser.add_argument("--text", metavar="PATH", help="write the text inventory to PATH instead of stdout")
    parser.add_argument("--strict", action="store_true", help="fail on a data or code surprise")
    parser.add_argument("--summary", action="store_true", help="print only the summary")
    parser.add_argument("--verify", metavar="MANIFEST", help="check a MethodCallerMigration manifest against the YAML and exit")
    parser.add_argument("--base", default="HEAD", help="the commit before the migration, for --verify (default HEAD)")
    args = parser.parse_args(argv)

    if args.verify:
        problems = verify_manifest(os.path.abspath(args.root), args.verify, args.base)
        for problem in problems:
            print(problem, file=sys.stderr)
        if not problems:
            print(f"{args.verify}: every site verified")
        return 1 if problems else 0

    result = inventory(os.path.abspath(args.root))
    if args.json:
        with open(args.json, "w", encoding="utf-8") as handle:
            handle.write(json_report(result))
    text = text_report(result)
    if args.text:
        with open(args.text, "w", encoding="utf-8") as handle:
            handle.write(text)
    if args.summary:
        for key, value in summarize(result).items():
            print(f"{key}: {value}")
    elif not args.text:
        print(text)
    if args.strict:
        problems = strict_problems(result)
        for problem in problems:
            print(problem, file=sys.stderr)
        return 1 if problems else 0
    return 0


if __name__ == "__main__":
    sys.exit(main())
