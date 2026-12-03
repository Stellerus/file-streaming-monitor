"""Fails when the line coverage in Cobertura reports is below a threshold.

    python tools/check_coverage.py <folder with coverage.cobertura.xml files> <minimum percent>

Used in CI for the Back-end criterion (unit tests of the business logic, at least 70 % coverage). The runsettings
file already limits the report to FileStreaming.Domain and FileStreaming.Application.
"""
import pathlib
import sys
import xml.etree.ElementTree as ET


def main() -> int:
    folder, minimum = pathlib.Path(sys.argv[1]), float(sys.argv[2])
    reports = list(folder.rglob("coverage.cobertura.xml"))
    if not reports:
        print(f"No coverage.cobertura.xml under {folder}")
        return 1

    covered = valid = 0
    for report in reports:
        root = ET.parse(report).getroot()
        covered += int(root.get("lines-covered", 0))
        valid += int(root.get("lines-valid", 0))

    percent = 100.0 * covered / valid if valid else 0.0
    print(f"Line coverage of Domain + Application: {percent:.1f} % ({covered}/{valid} lines); required: {minimum:.0f} %")
    return 0 if percent >= minimum else 1


if __name__ == "__main__":
    sys.exit(main())
