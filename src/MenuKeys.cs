using System.Windows.Forms;

namespace Tyg
{
    // Letter keys in a menu, as in the Windows Win+X menu: U, then U shuts down
    static class MenuKeys
    {
        // The letter also shows at the right of the item
        public static T Set<T>(T item, char key) where T : ToolStripItem
        {
            char c = char.ToUpperInvariant(key);
            item.Tag = c;
            var mi = item as ToolStripMenuItem;
            if (mi != null) { mi.ShortcutKeyDisplayString = c.ToString(); mi.ShowShortcutKeys = true; }
            return item;
        }

        // Plain letters only: Shift, Ctrl and Alt stay with the menu
        public static ToolStripItem Find(ToolStripItemCollection items, Keys k)
        {
            if ((k & Keys.Modifiers) != 0) return null;
            Keys code = k & Keys.KeyCode;
            if (code < Keys.A || code > Keys.Z) return null;
            char c = (char)('A' + (code - Keys.A));
            foreach (ToolStripItem it in items)
                if (it.Tag is char && (char)it.Tag == c && it.Available && it.Enabled) return it;
            return null;
        }

        // A submenu opens with its first item picked, so the next letter goes on in it
        public static bool Press(ToolStripDropDown menu, Keys k)
        {
            var it = Find(menu.Items, k);
            if (it == null) return false;
            var mi = it as ToolStripMenuItem;
            if (mi != null && mi.HasDropDownItems)
            {
                mi.Select();
                mi.ShowDropDown();
                foreach (ToolStripItem s in mi.DropDownItems)
                    if (s.Available && s.Enabled && !(s is ToolStripSeparator)) { s.Select(); break; }
                return true;
            }
            it.PerformClick();
            return true;
        }
    }

    sealed class KeyMenu : ContextMenuStrip
    {
        protected override bool ProcessCmdKey(ref Message msg, Keys k) { return MenuKeys.Press(this, k) || base.ProcessCmdKey(ref msg, k); }
    }

    sealed class KeySubMenu : ToolStripDropDownMenu
    {
        protected override bool ProcessCmdKey(ref Message msg, Keys k) { return MenuKeys.Press(this, k) || base.ProcessCmdKey(ref msg, k); }
    }
}
