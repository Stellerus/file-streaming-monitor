"""Generates docs/api/schemas/*.schema.json and docs/api/examples/responses/*.json from the OpenAPI file.

The specification is the single source; these files are derived from it so that examples and data models can be
used without an OpenAPI tool (JSON Schema validators, tests, mock data).

Usage:
  python tools/generate_api_artifacts.py          # write the files
  python tools/generate_api_artifacts.py --check  # fail if they are out of date (CI)
"""
import copy
import json
import pathlib
import sys

import yaml

ROOT = pathlib.Path(__file__).resolve().parents[1] / "docs" / "api"
SPEC = ROOT / "reference" / "openapi.yaml"
SCHEMAS = ROOT / "schemas"
RESPONSES = ROOT / "examples" / "responses"

spec = yaml.safe_load(SPEC.read_text(encoding="utf-8"))


def resolve(ref):
    node = spec
    for part in ref.lstrip("#/").split("/"):
        node = node[part]
    return node


def to_json_schema(node):
    """OpenAPI 3.0 schema → JSON Schema 2020-12; component refs point to the sibling files."""
    if isinstance(node, list):
        return [to_json_schema(n) for n in node]
    if not isinstance(node, dict):
        return node
    node = copy.deepcopy(node)
    if "$ref" in node:
        return {"$ref": node["$ref"].split("/")[-1] + ".schema.json"}
    nullable = node.pop("nullable", False)
    node.pop("example", None)
    result = {k: to_json_schema(v) for k, v in node.items()}
    if nullable:
        if "type" in result:
            result["type"] = [result["type"], "null"]
        if "enum" in result:
            result["enum"] = result["enum"] + [None]
    return result


def outputs():
    files = {}
    version = spec["info"]["version"]
    for name, schema in spec["components"]["schemas"].items():
        body = {
            "$schema": "https://json-schema.org/draft/2020-12/schema",
            "$id": f"{name}.schema.json",
            "title": name,
            "x-api-version": version,
            **to_json_schema(schema),
        }
        files[SCHEMAS / f"{name}.schema.json"] = json.dumps(body, indent=2, ensure_ascii=False) + "\n"

    for path, item in spec["paths"].items():
        for method, op in item.items():
            for status, response in op["responses"].items():
                if "$ref" in response:
                    response = resolve(response["$ref"])
                for media_type, media in response.get("content", {}).items():
                    if "json" not in media_type:
                        continue
                    for ex_name, ex in (media.get("examples") or {}).items():
                        if "$ref" in ex:
                            ex = resolve(ex["$ref"])
                        name = f"{op['operationId']}.{status}.{ex_name}.json"
                        files[RESPONSES / name] = json.dumps(ex["value"], indent=2, ensure_ascii=False) + "\n"
    return files


def main():
    check = "--check" in sys.argv
    stale = []
    for path, text in outputs().items():
        if check:
            if not path.exists() or path.read_text(encoding="utf-8") != text:
                stale.append(str(path.relative_to(ROOT)))
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8")
    if check and stale:
        print("Out of date (run python tools/generate_api_artifacts.py):\n  " + "\n  ".join(stale))
        sys.exit(1)
    print(("Up to date: " if check else "Written: ") + f"{len(outputs())} files")


if __name__ == "__main__":
    main()
