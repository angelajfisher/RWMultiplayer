#!/bin/sh
# Copies LanguageOverrides/ on top of the Languages/ submodule checkout.
#
# Why this exists: Languages/ is a submodule pointing at the upstream
# rwmt/Multiplayer-Locale repo. This fork has no personal fork of that repo
# to push fork-specific translation additions to, so those additions can't
# go through the submodule itself - they're carried here instead, as plain
# files in the main repo.
#
# Run this after cloning or after any `git submodule update` that touches
# Languages/, since that command resets the submodule checkout to upstream
# content and would otherwise drop these additions.
set -eu
cd "$(dirname "$0")"

find LanguageOverrides -type f | while IFS= read -r src; do
  dest="Languages/${src#LanguageOverrides/}"
  mkdir -p "$(dirname "$dest")"
  cp "$src" "$dest"
  echo "Applied: $dest"
done
