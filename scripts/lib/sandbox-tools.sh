# shellcheck shell=bash
# Names the public image of the stage tools of harness/image/Dockerfile. Source this file, never execute it.
# Source common.sh and shared-values.sh first and call load_shared_values, because the name comes from deploy/cade.env.

# The tag is a hash of the Dockerfile, the pins of the stage and the base image, so a changed input names another image.
sandbox_tools_image() {
  local dockerfile base digest tag
  dockerfile="$(repo_root)/harness/image/Dockerfile"
  base=$(sed -n 's/^FROM \([^ ]*\) AS tools$/\1/p' "$dockerfile")
  [ -n "$base" ] || die "harness/image/Dockerfile has no stage tools"
  digest=$(docker buildx imagetools inspect "$base" --format '{{.Manifest.Digest}}') || die "cannot read the digest of $base"
  tag=$(
    {
      cat "$dockerfile"
      printf '%s\n' "$digest" "$NODE_VERSION" "$NODE_SHA256" "$TMUX_VERSION" "$TMUX_SHA256"
    } | sha256sum | cut -c1-16
  )
  echo "$SANDBOX_TOOLS_IMAGE_NAME:$tag"
}
