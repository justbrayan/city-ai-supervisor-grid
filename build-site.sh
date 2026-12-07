#!/bin/sh
# Builds the shareable v6 site into dist/ (static files only: no build tools, no dependencies, no server code).
# Usage: sh build-site.sh   → upload or deploy the dist/ folder (Netlify Drop, GitHub Pages, Vercel, any static host).
# Local development is unchanged: keep editing prototype/v6/ and serve it as before.
set -e
cd "$(dirname "$0")"
rm -rf dist && mkdir dist
cp prototype/v6/index.html prototype/v6/*.js dist/
touch dist/.nojekyll   # GitHub Pages: serve files as-is
# every <script src> must exist next to index.html (relative paths only)
for f in $(grep -o '<script src="[^"]*"' dist/index.html | sed 's/<script src="//;s/"//'); do
  case "$f" in /*|http*) echo "absolute script path: $f" >&2; exit 1;; esac
  [ -f "dist/$f" ] || { echo "missing: $f" >&2; exit 1; }
done
echo "dist/ ready: $(ls dist | wc -l | tr -d ' ') files, $(du -sh dist | cut -f1)"
