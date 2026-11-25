"""Checks docs/api/reference/openapi.yaml beyond a generic linter.

* every $ref resolves;
* every operation has operationId, summary, tags and at least one response;
* every response with a body has an example, and every request body has one;
* every 4xx response uses Problem Details;
* every JSON example validates against its schema (OpenAPI 3.0 `nullable` is honoured).

Usage: python tools/check_openapi.py [docs/api/reference/openapi.yaml]
Requires: pyyaml, jsonschema.
"""
import copy
import sys

import jsonschema
import yaml

path = sys.argv[1] if len(sys.argv) > 1 else "docs/api/reference/openapi.yaml"
spec = yaml.safe_load(open(path, encoding="utf-8"))
errors = []


def resolve(ref):
    node = spec
    for part in ref.lstrip("#/").split("/"):
        node = node[part.replace("~1", "/").replace("~0", "~")]
    return node


def walk_refs(node, where):
    if isinstance(node, dict):
        for k, v in node.items():
            if k == "$ref":
                try:
                    resolve(v)
                except (KeyError, TypeError):
                    errors.append(f"{where}: unresolved $ref {v}")
            elif k not in ("example", "examples") or isinstance(v, dict):
                walk_refs(v, f"{where}/{k}")
    elif isinstance(node, list):
        for i, v in enumerate(node):
            walk_refs(v, f"{where}/{i}")


def deref(node):
    while isinstance(node, dict) and "$ref" in node:
        node = resolve(node["$ref"])
    return node


def to_json_schema(schema):
    """OpenAPI 3.0 schema -> JSON Schema (draft 2020-12) with refs inlined."""
    schema = copy.deepcopy(deref(schema))
    if isinstance(schema, dict):
        nullable = schema.pop("nullable", False)
        for key in ("example", "format", "description", "discriminator", "xml", "externalDocs", "deprecated"):
            schema.pop(key, None)
        for key in ("properties",):
            if key in schema:
                schema[key] = {k: to_json_schema(v) for k, v in schema[key].items()}
        for key in ("items", "additionalProperties", "not"):
            if isinstance(schema.get(key), dict):
                schema[key] = to_json_schema(schema[key])
        for key in ("allOf", "anyOf", "oneOf"):
            if key in schema:
                schema[key] = [to_json_schema(s) for s in schema[key]]
        if nullable:
            schema = {"anyOf": [schema, {"type": "null"}]}
    return schema


def check_example(value, schema, where):
    try:
        jsonschema.validate(value, to_json_schema(schema), cls=jsonschema.Draft202012Validator)
    except jsonschema.ValidationError as e:
        errors.append(f"{where}: example does not match schema: {e.message} at {list(e.absolute_path)}")


def check_media(media_type, media, where):
    media = deref(media)
    examples = []
    if "example" in media:
        examples.append(("example", media["example"]))
    for name, ex in (media.get("examples") or {}).items():
        examples.append((name, deref(ex).get("value")))
    if not examples:
        errors.append(f"{where} [{media_type}]: no example")
    if "json" in media_type and "schema" in media:
        for name, value in examples:
            check_example(value, media["schema"], f"{where} [{media_type}] example '{name}'")


walk_refs(spec, "#")

for p, item in spec["paths"].items():
    for method, op in item.items():
        where = f"{method.upper()} {p}"
        for field in ("operationId", "summary", "tags", "responses"):
            if field not in op:
                errors.append(f"{where}: missing {field}")
        for param in op.get("parameters", []):
            param = deref(param)
            if "description" not in param:
                errors.append(f"{where}: parameter {param['name']} has no description")
            if "example" not in param and "examples" not in param:
                errors.append(f"{where}: parameter {param['name']} has no example")
        if "requestBody" in op:
            for mt, media in deref(op["requestBody"])["content"].items():
                check_media(mt, media, f"{where} request")
        for status, resp in op["responses"].items():
            resp = deref(resp)
            if "description" not in resp:
                errors.append(f"{where} {status}: no description")
            content = resp.get("content", {})
            if status.startswith("4") and "application/problem+json" not in content:
                errors.append(f"{where} {status}: 4xx response is not application/problem+json")
            for mt, media in content.items():
                check_media(mt, media, f"{where} {status}")

for name, ex in spec["components"].get("examples", {}).items():
    if name in ("ActiveSession", "CompletedSession", "InterruptedSession", "FailedSession"):
        check_example(ex["value"], {"$ref": "#/components/schemas/Session"}, f"components/examples/{name}")
    if name == "SessionList":
        check_example(ex["value"], {"type": "array", "items": {"$ref": "#/components/schemas/Session"}},
                      f"components/examples/{name}")

operations = sum(1 for item in spec["paths"].values() for _ in item)
if errors:
    print("\n".join(errors))
    sys.exit(1)
print(f"OK: {len(spec['paths'])} paths, {operations} operations, all checks passed")
