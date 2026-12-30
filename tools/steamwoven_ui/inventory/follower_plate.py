"""The places of the follower barter's brass plate round the merchant's picture (`fixture.follower_plate`, art 825): its box, its outline and the two sockets, in original units. No drawing here and no numpy, so every tool can read them:
`follower_plate_build.py` draws the plate (ARC-UI-5995), `cycle_ring_build.py` the ring of a socket (ARC-UI-5976).

No ring is baked into the plate (owner rule 2026-12-11): the disc under a cycle button is dark, the brass round it flat; the viewer lays `hardware.cycle_ring` centred on each button.
"""
from __future__ import annotations

PLATE, RING = "fixture.follower_plate", "hardware.cycle_ring"
BY_ID = {PLATE: (PLATE,)}  # build_kit.fixture_tool asks which module cuts a fixture
PER_UNIT = 3.6
PLATE_BOX = (145, 26, 140, 80)  # x, y, width, height, units
RING_UNITS = 30
# The sockets' centres in units: measured on the original (the dome's centre, ring_kit.ORIGINAL_DOME on the button's table position (155, 55) and (253, 55)).
SOCKETS = ((166.42, 66.17), (264.42, 66.17))
# The original's edges, read from how far its half-covered edge pixels are brass: the frame, the black picture box (whole pixels) and the round lobes (the circles whose light fits its pixels best).
FRAME_OUTER = (179.7, 29.65, 250.2, 100.0)  # left, top, right, bottom
OPENING = (183.0, 33.0, 247.0, 97.0)
LOBES, LOBE_RADIUS = ((167.0, 65.9), (264.0, 65.9)), 17.1  # each reaches from its circle to the frame
CORNER = 0.3  # units: the frame's corner radius
UNDER_DOME = 11.0  # units: inside this the plate is the dark of the socket (the button covers it)
DARK = (26.0, 23.0, 5.0)
RING_IN, RING_OUT = 10.8, 13.4  # units: the ring's brass, from inside the button's edge to outside (`cycle_ring_build.py`)
