#!/usr/bin/env bash
# The publish job is the only job with write access. Never rebuild, move a tag,
# overwrite a release, or promote a draft created by a different workflow run.
set -euo pipefail
pkg=${1:?archive directory required}
test "$GITHUB_REPOSITORY" = veitnemed/touch_typing
test "$GITHUB_EVENT_NAME" = push
test "$(git rev-parse HEAD)" = "$PRODUCT_SHA"
test "$(cat "$pkg/SOURCE-SHA.txt")" = "$PRODUCT_SHA"
tag="v$(cat "$pkg/VERSION")"
[[ "$tag" =~ ^v[0-9]+\.[0-9]+\.[0-9]+(-beta\.[0-9]+)?$ ]]
case "$GITHUB_REF" in
  "refs/tags/$tag") ;;
  "refs/heads/release/verified-$tag")
    [[ "$tag" != *-beta.* ]]
    test "$(gh api "repos/$GITHUB_REPOSITORY/git/ref/heads/release/verified-$tag" --jq .object.sha)" = "$PRODUCT_SHA"
    ;;
  *) echo "Release ref does not match VERSION" >&2; exit 1 ;;
esac

notes="$RUNNER_TEMP/verified-release.md"
test -s "app/docs/releases/$tag.md"
{
  cat "app/docs/releases/$tag.md"
  printf '\n[Коммит %s](%s/%s/commit/%s) · [Проверки пакетов](%s/%s/actions/runs/%s)\n' \
    "${PRODUCT_SHA:0:8}" "$GITHUB_SERVER_URL" "$GITHUB_REPOSITORY" "$PRODUCT_SHA" \
    "$GITHUB_SERVER_URL" "$GITHUB_REPOSITORY" "$GITHUB_RUN_ID"
  printf '\nПриложение проверено из пакета на Ubuntu 24.04 в GitHub Actions. Для Windows проверены сборка и целостность ZIP без запуска приложения.\n'
} > "$notes"
python3 app/release_manifest.py "$tag" "$pkg" | cmp - "$pkg/update.json"
cd "$pkg"
sha256sum -c SHA256SUMS.txt
files=("touch-typing-$tag-linux-x64.tar.gz" "touch-typing-$tag-windows-x64.zip" SHA256SUMS.txt update.json SOURCE-SHA.txt)
release_type=()
latest=(--latest)
if [[ "$tag" == *-beta.* ]]; then
  release_type=(--prerelease)
  latest=(--latest=false)
else
  previous="$(gh api "repos/$GITHUB_REPOSITORY/releases/latest" --jq .tag_name)"
  test "$(printf '%s\n' "$tag" "$previous" | sort -V | tail -1)" = "$tag"
fi

if [[ "$GITHUB_REF" == refs/heads/* ]]; then
  # A failed API call must never be interpreted as an absent tag.
  exists="$(gh api "repos/$GITHUB_REPOSITORY/git/matching-refs/tags/$tag" \
    --jq "any(.[]; .ref == \"refs/tags/$tag\")")"
  if [[ "$exists" == false ]]; then
    gh api --method POST "repos/$GITHUB_REPOSITORY/git/refs" \
      -f ref="refs/tags/$tag" -f sha="$PRODUCT_SHA" --silent
  fi
fi
check_source() {
  test "$(gh api "repos/$GITHUB_REPOSITORY/commits/$tag" --jq .sha)" = "$PRODUCT_SHA"
}
check_source
if ! gh release view "$tag" --repo "$GITHUB_REPOSITORY" >/dev/null 2>&1; then
  gh release create "$tag" --repo "$GITHUB_REPOSITORY" --verify-tag --draft \
    "${release_type[@]}" --title "Nabirashka ${tag#v}" --notes-file "$notes"
fi
draft="$(gh release view "$tag" --repo "$GITHUB_REPOSITORY" --json isDraft --jq .isDraft)"
if [[ "$draft" == true ]]; then
  # Only resume a draft whose full notes (including SHA and run ID) match.
  test "$(gh release view "$tag" --repo "$GITHUB_REPOSITORY" --json body --jq .body | tr -d '\r')" = "$(cat "$notes")"
  existing="$(gh release view "$tag" --repo "$GITHUB_REPOSITORY" --json assets --jq '.assets[].name')"
  for name in "${files[@]}"; do
    if ! grep -Fxq "$name" <<< "$existing"; then
      gh release upload "$tag" --repo "$GITHUB_REPOSITORY" "$name"
    fi
  done
fi
verify_downloads() {
  local downloaded
  downloaded="$(mktemp -d)"
  gh release download "$tag" --repo "$GITHUB_REPOSITORY" --dir "$downloaded"
  diff -u <(printf '%s\n' "${files[@]}" | LC_ALL=C sort) <(ls -1A "$downloaded" | LC_ALL=C sort)
  for name in "${files[@]}"; do cmp "$name" "$downloaded/$name"; done
  (cd "$downloaded" && sha256sum -c SHA256SUMS.txt)
}
verify_downloads
if [[ "$draft" == true ]]; then
  check_source
  gh release edit "$tag" --repo "$GITHUB_REPOSITORY" --draft=false "${release_type[@]}" "${latest[@]}"
  verify_downloads
fi
check_source
test "$(gh release view "$tag" --repo "$GITHUB_REPOSITORY" --json isDraft --jq .isDraft)" = false
