using System.Globalization;
using System.Text.Json;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Combat;

namespace Arcanum.World;

/// <summary>The options window's pages: the original's three in its order (window 6 buttons 4000–4002, ledger OP1), then the project's own for the gamepad.</summary>
public enum AreaOptionsPage { Game = 0, Video = 1, Sound = 2, Controls = 3, Gamepad = 4 }
