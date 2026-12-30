"""Builds item-categories.json (item id -> [shop category, sub category]) from the game data items.json.

Usage: python -I tools/generate_item_categories.py <items.json>
"""
import json
import sys
from pathlib import Path

OUTPUT = Path(__file__).resolve().parent.parent / "src/AFMReforge.App/Data/item-categories.json"


def main(source: str) -> None:
    with open(source, encoding="utf-8") as handle:
        groups = json.load(handle)["items"]
    categories = {}
    for key, value in groups.items():
        if key.startswith("@"):
            continue
        for item in value if isinstance(value, list) else [value]:
            if isinstance(item, dict) and item.get("@shopcategory"):
                categories[item["@uniquename"]] = [item["@shopcategory"], item.get("@shopsubcategory1", "other")]
    OUTPUT.write_text(json.dumps(categories, separators=(",", ":"), sort_keys=True) + "\n", encoding="utf-8")
    print(f"{len(categories)} items -> {OUTPUT}")


if __name__ == "__main__":
    main(sys.argv[1])
