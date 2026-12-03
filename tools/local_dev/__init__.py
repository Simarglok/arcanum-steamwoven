"""Private, stdlib-only local launch and artifact-retention support."""
import os

# ARC-DEV-3829: variables with which a caller names one repository for git (`git rev-parse --local-env-vars`, without the two that
# only carry the caller's `-c` settings). They win over `git -C` and `cwd=`, so a test's temporary repository, or a repository the
# launcher names itself, would silently become the caller's: its config, refs and index written. Every git started by the launcher
# or by a test of this package names its repository, so they are dropped from this process once, when the package is imported.
CALLER_REPOSITORY_VARIABLES = (
    "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_COMMON_DIR", "GIT_CONFIG", "GIT_DIR", "GIT_GRAFT_FILE", "GIT_IMPLICIT_WORK_TREE",
    "GIT_INDEX_FILE", "GIT_NO_REPLACE_OBJECTS", "GIT_OBJECT_DIRECTORY", "GIT_PREFIX", "GIT_REPLACE_REF_BASE", "GIT_SHALLOW_FILE",
    "GIT_WORK_TREE",
)
for _name in CALLER_REPOSITORY_VARIABLES:
    os.environ.pop(_name, None)
