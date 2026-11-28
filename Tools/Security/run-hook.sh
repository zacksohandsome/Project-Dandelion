#!/bin/sh

hook=$1
shift
root=$(git rev-parse --show-toplevel) || exit 1
common_dir=$(git rev-parse --path-format=absolute --git-common-dir) || exit 1
legacy="$common_dir/hooks/$hook"

scan() {
    scanner="$root/Tools/Security/check_secrets.py"
    if [ ! -f "$scanner" ] || ! command -v python >/dev/null 2>&1; then
        echo 'Security scanner or Python is missing.' >&2
        return 1
    fi
    python -B "$scanner" "$@"
}

run_legacy() {
    if [ -x "$legacy" ]; then
        exec "$legacy" "$@"
    fi
}

case "$hook" in
    pre-commit)
        scan --mode staged || exit $?
        run_legacy "$@"
        ;;
    commit-msg)
        scan --mode message --message-file "$1" || exit $?
        run_legacy "$@"
        ;;
    pre-push)
        updates=$(mktemp) || exit 1
        trap 'rm -f -- "$updates"' EXIT
        trap 'exit 1' HUP INT TERM
        cat > "$updates" || exit 1
        scan --mode push < "$updates" || exit $?
        if [ -x "$legacy" ]; then
            "$legacy" "$@" < "$updates"
        fi
        ;;
    post-checkout|post-commit|post-merge)
        run_legacy "$@"
        ;;
    *)
        exit 1
        ;;
esac
