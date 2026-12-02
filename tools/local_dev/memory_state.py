"""ARC-DEV-3681: what the Mac's memory looked like when a timing measurement (`./arcanum run --kind solo`) started.

.NET on macOS turns to blocking garbage collections when the system reads near full (#3414), and idle agent sessions
kept open in Orca hold memory. The rule is docs/workflow/toolchain.md#solo-runs-arc-dev-3443.
"""
from __future__ import annotations

from dataclasses import dataclass
import re
import subprocess
from typing import Any, Callable

# The system-wide free percentage below which a measurement is warned (or refused with --strict-memory). The #3414
# measurements were made with `kern.memorystatus_level` at 63 % free, where .NET already read a memory load of 97-99 %
# (docs/workflow/mac-performance-monitoring.md), so a run with less free than that is not comparable with them.
LOW_FREE_PERCENT = 60
MEMORY_PRESSURE_COMMAND = ("/usr/bin/memory_pressure", "-Q")
PRESSURE_LEVEL_COMMAND = ("/usr/sbin/sysctl", "-n", "kern.memorystatus_vm_pressure_level")
PRESSURE_LEVELS = {"1": "normal", "2": "warning", "4": "critical"}
READ_SECONDS = 10.0
FREE_LINE = re.compile(r"^System-wide memory free percentage:\s*(\d{1,3})%\s*$", re.MULTILINE)
ADVICE = ("turn on Orca agent hibernation (Settings > Experimental > Agent hibernation) and close idle agent sessions; "
          "`orca diagnostics memory` shows what holds the memory")


@dataclass(frozen=True)
class MemoryState:
    """One reading; None is a value that could not be read."""
    free_percent: int | None
    pressure: str | None

    @property
    def low(self) -> bool:
        """An unreadable free percentage is never low."""
        return self.free_percent is not None and self.free_percent < LOW_FREE_PERCENT

    def describe(self) -> str:
        free = "unreadable" if self.free_percent is None else f"{self.free_percent}%"
        return f"memory free={free} pressure={self.pressure or 'unreadable'}{' (low)' if self.low else ''}"

    def warning(self) -> str | None:
        if not self.low:
            return None
        return (f"memory is low: {self.free_percent}% free, below {LOW_FREE_PERCENT}%; .NET may collect garbage with "
                f"blocking pauses and spoil the timings (#3414); {ADVICE}")


def parse(memory_pressure: str, pressure_level: str) -> MemoryState:
    """The reading in the output of MEMORY_PRESSURE_COMMAND and PRESSURE_LEVEL_COMMAND."""
    found = FREE_LINE.search(memory_pressure)
    free = int(found.group(1)) if found else None
    return MemoryState(free if free is not None and free <= 100 else None, PRESSURE_LEVELS.get(pressure_level.strip()))


def _output(command: tuple[str, ...], call: Callable[..., Any]) -> str:
    try:
        result = call(list(command), stdin=subprocess.DEVNULL, capture_output=True, text=True, errors="replace",
                      timeout=READ_SECONDS)
    except (OSError, subprocess.SubprocessError):
        return ""
    return result.stdout if result.returncode == 0 else ""


def read(call: Callable[..., Any] = subprocess.run) -> MemoryState:
    """The memory state now. Never raises: a tool that is missing, fails or hangs leaves its value unreadable."""
    return parse(_output(MEMORY_PRESSURE_COMMAND, call), _output(PRESSURE_LEVEL_COMMAND, call))
