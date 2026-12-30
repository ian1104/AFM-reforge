"""Builds src/AFMReforge.App/Data/weapon-recipes.json from ao-bin-dumps items.json.

Usage: python -I tools/generate_weapon_recipes.py <items.json>
"""
import json
import pathlib
import sys

OUT = pathlib.Path(__file__).resolve().parent.parent / "src/AFMReforge.App/Data/weapon-recipes.json"


def as_list(value):
    if value is None:
        return []
    return value if isinstance(value, list) else [value]


def materials(requirements):
    """The first ordinary recipe (faction token recipes are skipped)."""
    for requirement in as_list(requirements):
        rows = as_list(requirement.get("craftresource"))
        if rows and not any("TOKEN" in row["@uniquename"] for row in rows):
            if int(requirement.get("@amountcrafted", 1)) != 1:
                return None
            return [[r["@uniquename"], int(r["@count"]), r.get("@maxreturnamount") != "0"] for r in rows]
    return None


recipes = []
items = json.load(open(sys.argv[1], encoding="utf-8"))["items"]
item_values = {
    item["@uniquename"]: float(item["@itemvalue"])
    for group in items.values() if isinstance(group, (list, dict))
    for item in as_list(group)
    if isinstance(item, dict) and "@itemvalue" in item
}
for item in items["weapon"]:
    if (item.get("@shopcategory") != "weapons" or item["@tier"] not in "45678"
            or not item.get("@craftingcategory")):
        continue
    base = materials(item.get("craftingrequirements"))
    if base is None:
        continue
    levels, upgrades = {"0": base}, []
    for enchant in as_list(item.get("enchantments", {}).get("enchantment")):
        level = enchant["@enchantmentlevel"]
        rows = materials(enchant.get("craftingrequirements"))
        if rows:
            levels[level] = rows
        step = enchant.get("upgraderequirements", {}).get("upgraderesource")
        if step and int(level) == len(upgrades) + 1:
            upgrades.append([step["@uniquename"], int(step["@count"])])
    # The station usage fee is based on the item value: the sum of the material values.
    values = {level: round(sum(item_values[name] * count for name, count, _ in rows), 2) for level, rows in levels.items()}
    recipes.append({"id": item["@uniquename"], "category": item["@craftingcategory"],
                    "levels": levels, "upgrades": upgrades, "values": values})

OUT.write_text(json.dumps({"recipes": recipes}, separators=(",", ":")), encoding="utf-8")
print(len(recipes), "recipes ->", OUT)
