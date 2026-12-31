#!/bin/sh
# Media never goes to GitHub: it lives in Firebase Storage (Docs/MEDIA.md).  This stops a commit or a push that carries any.
#   sh Tools/check_no_media.sh install     once per clone: runs the check from the pre-commit and pre-push hooks
#   sh Tools/check_no_media.sh commit      what is staged now
#   sh Tools/check_no_media.sh push        what this branch has that no remote branch has yet
# Deleting media, moving it unchanged and merging a teammate's branch are all fine.
types='png|jpe?g|jfif|gif|webp|bmp|tiff?|tga|psd|exr|hdr|ico|icns|svg|ai|eps|avif|heic|mp4|m4v|mov|avi|mkv|webm|ogv|wmv|wav|mp3|ogg|oga|opus|aiff?|flac|m4a|aac|wma|fbx|obj|mtl|blend1?|glb|gltf|dae|3ds|max|mb|ma|stl|ply|usdz?|usdc|bin|anim|ttf|otf|ttc|woff2?|eot'
root=$(git rev-parse --show-toplevel) || exit 1
cd "$root" || exit 1
tab=$(printf '\t')

# status + path lines in, media paths out (an unchanged move, R100, adds nothing)
media() { grep -v '^R100' | sed "s/.*$tab//" | grep -iE "\.($types)\$"; }

stop() {
    printf '\nStopped: media files do not go to GitHub.\n%s\n\n' "$1" >&2
    printf 'Put them in Media/ and upload them to Firebase Storage instead (Docs/MEDIA.md).\n' >&2
    exit 1
}

case "$1" in
commit)
    found=$(git -c core.quotepath=off diff --cached --name-status -M --diff-filter=ACMRT | media)
    if [ -n "$found" ] && git rev-parse -q --verify MERGE_HEAD >/dev/null; then
        # a merge: what is exactly as the other branch has it is not ours
        theirs=$(git -c core.quotepath=off diff --cached --name-status -M --diff-filter=ACMRT MERGE_HEAD | media)
        found=$(printf '%s\n' "$found" | while IFS= read -r f; do printf '%s\n' "$theirs" | grep -Fx -- "$f"; done)
    fi
    [ -z "$found" ] || stop "$found"
    ;;
push)
    found=$(for c in $(git rev-list --no-merges HEAD --not --remotes); do
        git -c core.quotepath=off diff-tree --root --no-commit-id -r --name-status -M --diff-filter=ACMRT "$c" | media | sed "s/^/$(git rev-parse --short "$c")  /"
    done)
    [ -z "$found" ] || stop "$found"
    ;;
pre-push)
    # git's own list of what is being pushed: <local ref> <local sha> <remote ref> <remote sha>
    found=$(while read -r _ sha _ _; do
        case "$sha" in *[!0]*) ;; *) continue ;; esac          # (a branch being deleted)
        for c in $(git rev-list --no-merges "$sha" --not --remotes); do
            git -c core.quotepath=off diff-tree --root --no-commit-id -r --name-status -M --diff-filter=ACMRT "$c" | media | sed "s/^/$(git rev-parse --short "$c")  /"
        done
    done)
    [ -z "$found" ] || stop "$found"
    ;;
install)
    hooks=$(git rev-parse --git-path hooks); mkdir -p "$hooks"
    # (a clone on a branch without this script yet: nothing to run)
    add() {
        [ -f "$hooks/$1" ] || printf '#!/bin/sh\n' > "$hooks/$1"
        if grep -q check_no_media "$hooks/$1"; then echo "$1: already there"; return; fi
        { head -n 1 "$hooks/$1"; printf '%s\n' "$2"; tail -n +2 "$hooks/$1"; } > "$hooks/$1.new" && cat "$hooks/$1.new" > "$hooks/$1" && rm "$hooks/$1.new"
        chmod +x "$hooks/$1"; echo "$1: added"
    }
    add pre-commit '[ ! -f Tools/check_no_media.sh ] || sh Tools/check_no_media.sh commit || exit 1'
    # (the list git gives on stdin is read here and handed on to Git LFS, which needs it too)
    add pre-push 'refs=$(cat)
[ ! -f Tools/check_no_media.sh ] || printf "%s\n" "$refs" | sh Tools/check_no_media.sh pre-push || exit 1
exec <<REFS
$refs
REFS'
    ;;
*) echo "usage: sh Tools/check_no_media.sh install|commit|push" >&2; exit 2 ;;
esac
