// The desktop is kept uncrowded: small skirmishes, the dragon duel, the boss duel and the Yeti; no buildings or machines.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace NightfallMoonClock
{
    partial class SnowWorld
    {
        public bool DesktopCalm;
        public bool BattleOn { get { return battleOn; } }
        public void ClearGround()   // take any ground units already out there off the desktop
        {
            soldiers.Clear(); battleOn = false; gingers.Clear(); marchers.Clear(); rides.Clear(); groundForts.Clear(); groundCats.Clear();
            builders.Clear(); teamCannons.Clear(); outposts.Clear(); fisher = null; if (controlled is Soldier) controlled = null;
        }
    }
}
