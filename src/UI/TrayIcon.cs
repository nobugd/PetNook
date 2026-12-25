using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using PetNook.Core;

namespace PetNook.UI
{
    /// <summary>系统托盘图标与原生托盘菜单（支持一键切换三只桌宠形象）。</summary>
    public sealed class TrayIcon : IDisposable
    {
        private readonly PetSession _session;
        private readonly NotifyIcon _notify;
        private readonly ContextMenuStrip _menu;
        private readonly ToolStripMenuItem _openItem;
        private readonly ToolStripMenuItem _switchMenu;
        private readonly ToolStripMenuItem _styleItem;
        private readonly ToolStripMenuItem _petItem;
        private readonly ToolStripMenuItem _eatItem;
        private readonly ToolStripMenuItem _playItem;
        private readonly ToolStripMenuItem _sleepItem;
        private readonly ToolStripMenuItem _toggleVisibleItem;
        private readonly ToolStripMenuItem _exitItem;
        private readonly Action _openDashboard;
        private readonly Action _togglePetVisibility;
        private readonly Func<bool> _isPetVisible;
        private readonly Action _showPet;
        private readonly Action _exit;
        private Icon _ownedIcon;

        public TrayIcon(PetSession session, Action openDashboard, Action togglePetVisibility, Func<bool> isPetVisible, Action showPet, Action exit)
        {
            _session = session;
            _openDashboard = openDashboard;
            _togglePetVisibility = togglePetVisibility;
            _isPetVisible = isPetVisible;
            _showPet = showPet;
            _exit = exit;

            _menu = new ContextMenuStrip();
            _menu.ShowImageMargin = false;
            _menu.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);

            _openItem = new ToolStripMenuItem("打开小窝");
            _openItem.Font = new Font(_menu.Font, FontStyle.Bold);
            _openItem.Click += delegate { Invoke(_openDashboard); };
            _menu.Items.Add(_openItem);

            _switchMenu = new ToolStripMenuItem("切换宠物形象");
            _menu.Items.Add(_switchMenu);

            _styleItem = new ToolStripMenuItem("切换为灵动矢量版");
            _styleItem.Click += delegate
            {
                WithPet(delegate { _session.SetRenderStyle(_session.IsVectorStyle ? "sprite" : "vector"); });
            };
            _menu.Items.Add(_styleItem);
            _menu.Items.Add(new ToolStripSeparator());

            _petItem = new ToolStripMenuItem("摸摸");
            _petItem.Click += delegate { WithPet(delegate { _session.Trigger(PetAction.Pet); }); };
            _menu.Items.Add(_petItem);

            _eatItem = new ToolStripMenuItem("喂点好吃的");
            _eatItem.Click += delegate { WithPet(delegate { _session.Trigger(PetAction.Eat); }); };
            _menu.Items.Add(_eatItem);

            _playItem = new ToolStripMenuItem("一起玩耍");
            _playItem.Click += delegate { WithPet(delegate { _session.Trigger(PetAction.Play); }); };
            _menu.Items.Add(_playItem);

            _sleepItem = new ToolStripMenuItem("哄它睡觉");
            _sleepItem.Click += delegate { WithPet(delegate { _session.Trigger(PetAction.Sleep); }); };
            _menu.Items.Add(_sleepItem);
            _menu.Items.Add(new ToolStripSeparator());

            _toggleVisibleItem = new ToolStripMenuItem("隐藏桌宠");
            _toggleVisibleItem.Click += delegate { Invoke(_togglePetVisibility); };
            _menu.Items.Add(_toggleVisibleItem);

            _menu.Items.Add(new ToolStripSeparator());
            _exitItem = new ToolStripMenuItem("退出栖宠");
            _exitItem.Click += delegate { Invoke(_exit); };
            _menu.Items.Add(_exitItem);

            _menu.Opening += OnMenuOpening;

            _notify = new NotifyIcon();
            _notify.Icon = LoadIcon();
            _notify.Text = "栖宠 PetNook";
            _notify.ContextMenuStrip = _menu;
            _notify.DoubleClick += delegate { Invoke(_openDashboard); };
            _notify.Visible = true;
            _session.Changed += OnSessionChanged;
        }

        private Icon LoadIcon()
        {
            try
            {
                string path = DataPaths.IconPath;
                if (File.Exists(path))
                {
                    _ownedIcon = new Icon(path, SystemInformation.SmallIconSize);
                    return _ownedIcon;
                }
            }
            catch (Exception ex)
            {
                AppLog.Write("加载托盘图标失败，改用程序图标。", ex);
            }
            try
            {
                Icon extracted = Icon.ExtractAssociatedIcon(StartupManager.ExecutablePath);
                if (extracted != null)
                {
                    _ownedIcon = extracted;
                    return _ownedIcon;
                }
            }
            catch
            {
            }
            return SystemIcons.Application;
        }

        private void OnSessionChanged(object sender, EventArgs e)
        {
            if (_menu.Visible)
            {
                RefreshLabels();
            }
        }

        private void OnMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            RefreshLabels();
        }

        private void RefreshLabels()
        {
            string name = _session.Settings.PetName;
            _petItem.Text = "摸摸" + name;
            _sleepItem.Text = _session.IsAsleep ? "叫醒它" : "哄它睡觉";
            _styleItem.Text = _session.IsVectorStyle ? "切换为：原画精灵版" : "切换为：灵动矢量版";
            bool visible = true;
            try
            {
                visible = _isPetVisible();
            }
            catch
            {
                visible = true;
            }
            _toggleVisibleItem.Text = visible ? "隐藏桌宠" : "显示桌宠";

            _switchMenu.DropDownItems.Clear();
            foreach (PetPack pack in _session.Packs.Packs)
            {
                bool selected = string.Equals(pack.Id, _session.Settings.AssetPackId, StringComparison.OrdinalIgnoreCase);
                string packId = pack.Id;
                ToolStripMenuItem item = new ToolStripMenuItem((selected ? "✓ " : "   ") + pack.Name);
                item.Click += delegate
                {
                    WithPet(delegate { _session.SelectPack(packId); });
                };
                _switchMenu.DropDownItems.Add(item);
            }
        }

        private void WithPet(Action action)
        {
            if (!_isPetVisible())
            {
                _showPet();
            }
            action();
        }

        private static void Invoke(Action action)
        {
            if (action != null)
            {
                action();
            }
        }

        public void ShowBalloon(string title, string text)
        {
            try
            {
                _notify.BalloonTipTitle = title;
                _notify.BalloonTipText = text;
                _notify.BalloonTipIcon = ToolTipIcon.Info;
                _notify.ShowBalloonTip(2600);
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            _session.Changed -= OnSessionChanged;
            _menu.Opening -= OnMenuOpening;
            _notify.Visible = false;
            _notify.Dispose();
            _menu.Dispose();
            if (_ownedIcon != null)
            {
                _ownedIcon.Dispose();
                _ownedIcon = null;
            }
        }
    }
}
