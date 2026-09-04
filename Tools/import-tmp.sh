#!/usr/bin/env bash
# Restores TextMeshPro's runtime resources (font atlas, shaders, settings).
#
# Unity normally offers these through a first-run dialog. Both AssetDatabase.ImportPackage
# and TMP's own importer are asynchronous, so a headless batch run exits before they write
# anything and reports success having imported nothing. A .unitypackage is just a gzipped
# tar of <guid>/{asset,asset.meta,pathname}, so this unpacks it directly instead.
set -euo pipefail
cd "$(dirname "$0")/.."

PKG=$(ls -d Library/PackageCache/com.unity.ugui@*/"Package Resources"/"TMP Essential Resources.unitypackage" 2>/dev/null | head -1)
if [ -z "${PKG:-}" ]; then
  echo "Could not find TMP Essential Resources.unitypackage. Let Unity resolve packages first." >&2
  exit 1
fi

TMPDIR_X=$(mktemp -d)
trap 'rm -rf "$TMPDIR_X"' EXIT
tar -xzf "$PKG" -C "$TMPDIR_X"

count=0
for d in "$TMPDIR_X"/*/; do
  [ -f "$d/pathname" ] && [ -f "$d/asset" ] || continue
  rel=$(head -1 "$d/pathname" | tr -d '\r')
  mkdir -p "$(dirname "$rel")"
  cp "$d/asset" "$rel"
  [ -f "$d/asset.meta" ] && cp "$d/asset.meta" "$rel.meta"
  count=$((count+1))
done

echo "Restored $count TextMeshPro assets into Assets/TextMesh Pro."
