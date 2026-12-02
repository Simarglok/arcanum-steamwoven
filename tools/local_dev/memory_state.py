"""ARC-DEV-3681: what the Mac's memory looked like when a timing measurement (`./arcanum run --kind solo`) started.

.NET on macOS turns to blocking garbage collections when the system reads near full (#3414), and idle agent sessions
kept open in Orca hold memory. The rule is docs/workflow/toolchain.md#solo-runs-arc-dev-3443.
"""
from __future__ import annotations

from dataclasses import dataclass
import re
import subprocess
from typing import Any, Callable

# ARC-DEV-3701: a reading is low when macOS itself says so (the pressure level). The free percentage decides only when
# the level cannot be read. This Mac reads 33-58 % free on an ordinary day, so the fallback sits well below that range:
# a value under it is not an ordinary day, and a normal day never warns through it.
LOW_PRESSURE_LEVELS = ("warning", "critical")
FALLBACK_LOW_FREE_PERCENT = 20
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
        """The pressure level decides; without a readable level, free memory below the fallback. Nothing readable is
        never low."""
        if self.pressure is not None:
            return self.pressure in LOW_PRESSURE_LEVELS
        return self.free_percent is not None and self.free_percent < FALLBACK_LOW_FREE_PERCENT

    def describe(self) -> str:
        free = "unreadable" if self.free_percent is None else f"{self.free_percent}%"
        return f"memory free={free} pressure={self.pressure or 'unreadable'}{' (low)' if self.low else ''}"

    def warning(self) -> str | None:
        if not self.low:
            return None
        free = "unreadable" if self.free_percent is None else f"{self.free_percent}%"
        why = (f"pressure level {self.pressure} ({free} free)" if self.pressure is not None else
               f"{free} free, below {FALLBACK_LOW_FREE_PERCENT}% (pressure level unreadable)")
        return f"memory is low: {why}; .NET may collect garbage with blocking pauses and spoil the timings (#3414); {ADVICE}"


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
