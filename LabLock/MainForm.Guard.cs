using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace LabLock
{
    /// <summary>
    /// The Browser guard page: the words that close the browser and the notice the student sees.
    /// The words come from the Pi-hole's Teleporter backup (read here, no other program needed) and from
    /// words typed here. Save writes LabLock-guard.txt and LabLock-guard.png next to LabLock.exe; the
    /// "Browser guard" line of the Lockdown checklist then sends them to the PC.
    /// </summary>
    internal sealed partial class MainForm
    {
        private static readonly string[] GuardActions = { "Window", "Tab", "Browser", "None" };
        private static readonly string[] GuardActionNames =
        {
            "Close the browser window", "Close only the tab", "Close the whole browser", "Only show the notice"
        };

        private GuardBook guardBook;
        private bool guardDirty;
        private bool guardFilling;

        private Label lblGuardSource;
        private Label lblGuardWords;
        private Label lblGuardSaved;
        private Panel guardCatList;
        private Panel guardWordList;
        private InputBox inGuardSearch;
        private InputBox inGuardNew;
        private InputBox inGuardTitle;
        private TextBox txtGuardMessage;
        private InputBox inGuardCount;
        private InputBox inGuardFooter;
        private InputBox inGuardSeconds;
        private Picker pickGuardAction;
        private PictureBox picGuard;
        private Label lblGuardPicture;
        private InputBox inGuardTest;
        private Label lblGuardTest;
        private InputBox inGuardAllow;
        private InputBox inGuardExclude;

        private void BuildGuardPage(Panel page)
        {
            // ---- where the words come from
            Panel source = AddCard(page, 16, 6, 476, 250);
            AddLabel(source, "WORDS FROM THE PI-HOLE", LabelX, 10, 440, RoleGroup);
            AddButton(source, "Load Teleporter backup...", 14, 32, 220, 30, RolePrimary, OnGuardLoadClick);
            AddButton(source, "Open the file", 242, 32, 110, 30, null, OnGuardOpenFileClick);
            lblGuardSource = AddLabel(source, "", LabelX, 68, 448, RoleSubtle);
            lblGuardSource.Height = 36;
            guardCatList = new Panel();
            guardCatList.SetBounds(10, 106, 456, 136);
            guardCatList.AutoScroll = true;
            guardCatList.Resize += OnListResize;
            source.Controls.Add(guardCatList);

            // ---- the words
            Panel words = AddCard(page, 16, 262, 476, 320);
            words.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            lblGuardWords = AddLabel(words, "", LabelX, 10, 448, RoleGroup);
            inGuardSearch = AddInput(words, 14, 34, 200);
            inGuardSearch.TextChanged += delegate(object sender, EventArgs e) { FillGuardWords(); };
            inGuardNew = AddInput(words, 222, 34, 170);
            inGuardNew.KeyDown += OnGuardNewKeyDown;
            AddButton(words, "Add", 398, 34, 64, 28, null, OnGuardAddClick);
            guardWordList = new Panel();
            guardWordList.SetBounds(10, 70, 456, 242);
            guardWordList.Anchor = AnchorAll;
            guardWordList.AutoScroll = true;
            guardWordList.Resize += OnListResize;
            words.Controls.Add(guardWordList);

            // ---- the notice
            Panel notice = AddCard(page, 508, 6, 476, 356);
            AddLabel(notice, "THE NOTICE THE STUDENT SEES", LabelX, 10, 440, RoleGroup);
            inGuardTitle = AddField(notice, "Title", 32, FieldX, 344);
            AddLabel(notice, "Message", LabelX, 71, LabelWidth, RoleSubtle);
            txtGuardMessage = new TextBox();
            txtGuardMessage.Multiline = true;
            txtGuardMessage.BorderStyle = BorderStyle.FixedSingle;
            txtGuardMessage.SetBounds(FieldX, 66, 344, 54);
            notice.Controls.Add(txtGuardMessage);
            inGuardCount = AddField(notice, "Countdown", 126, FieldX, 344);
            inGuardFooter = AddField(notice, "Footer", 160, FieldX, 344);
            inGuardSeconds = AddField(notice, "Seconds", 194, FieldX, 56);
            AddLabel(notice, "Then", 184, 199, 46, RoleSubtle);
            pickGuardAction = new Picker();
            pickGuardAction.SetBounds(232, 194, 230, 28);
            foreach (string name in GuardActionNames) pickGuardAction.AddItem(L.T(name));
            pickGuardAction.SelectionChanged += OnGuardChanged;
            notice.Controls.Add(pickGuardAction);

            AddLabel(notice, "Picture", LabelX, 235, LabelWidth, RoleSubtle);
            picGuard = new PictureBox();
            picGuard.SizeMode = PictureBoxSizeMode.Zoom;
            picGuard.BackColor = Color.White;
            picGuard.SetBounds(FieldX, 230, 150, 62);
            notice.Controls.Add(picGuard);
            AddButton(notice, "Choose...", 276, 230, 90, 28, null, OnGuardPictureClick);
            AddButton(notice, "Remove", 372, 230, 90, 28, null, OnGuardNoPictureClick);
            lblGuardPicture = AddLabel(notice, "", 276, 266, 186, RoleSubtle);

            AddButton(notice, "Preview the notice", 14, 306, 220, 36, null, OnGuardPreviewClick);
            AddButton(notice, "Save", 242, 306, 220, 36, RolePrimary, OnGuardSaveClick);

            foreach (InputBox box in new InputBox[] { inGuardTitle, inGuardCount, inGuardFooter, inGuardSeconds })
            {
                box.TextChanged += OnGuardChanged;
            }
            txtGuardMessage.TextChanged += OnGuardChanged;

            // ---- try a title, and the exceptions
            Panel test = AddCard(page, 508, 368, 476, 214);
            AddLabel(test, "TRY A WINDOW TITLE", LabelX, 10, 440, RoleGroup);
            inGuardTest = AddInput(test, 14, 32, 448);
            inGuardTest.Text = "crazy games - Google Search";
            inGuardTest.TextChanged += delegate(object sender, EventArgs e) { TestGuardTitle(); };
            lblGuardTest = AddLabel(test, "", LabelX, 66, 448, null);
            inGuardAllow = AddField(test, "Never for", 92, FieldX, 344);
            inGuardAllow.TextChanged += OnGuardChanged;
            inGuardExclude = AddField(test, "Not for users", 126, FieldX, 344);
            inGuardExclude.TextChanged += OnGuardChanged;
            lblGuardSaved = AddLabel(test, "", LabelX, 162, 448, RoleSubtle);
            lblGuardSaved.Height = 46;
        }

        // ------------------------------------------------------------------ filling

        /// <summary>Called when the page is shown: reads LabLock-guard.txt the first time.</summary>
        private void LoadGuardPage()
        {
            if (guardBook != null) return;
            guardBook = GuardBook.Load(GuardConfig.FilePath);
            ShowGuardOptions();
            FillGuardCategories();
            FillGuardWords();
            ShowGuardPicture();
            guardDirty = false;
            ShowGuardSaved();
        }

        private void ShowGuardOptions()
        {
            guardFilling = true;
            GuardConfig o = guardBook.Options;
            inGuardTitle.Text = o.Title;
            txtGuardMessage.Text = o.Message.Replace("\n", "\r\n");
            inGuardCount.Text = o.CountText;
            inGuardFooter.Text = o.Footer;
            inGuardSeconds.Text = o.Seconds.ToString();
            int action = Array.IndexOf(GuardActions, o.Action);
            pickGuardAction.SelectedIndex = action < 0 ? 0 : action;
            inGuardAllow.Text = string.Join("; ", o.Allow.ToArray());
            inGuardExclude.Text = string.Join("; ", o.Exclude.ToArray());
            guardFilling = false;
        }

        /// <summary>Copies the typed texts and options back into the book.</summary>
        private void ReadGuardOptions()
        {
            GuardConfig o = guardBook.Options;
            o.Title = inGuardTitle.Text.Trim();
            o.Message = txtGuardMessage.Text.Replace("\r\n", "\n").Trim();
            o.CountText = inGuardCount.Text.Trim();
            o.Footer = inGuardFooter.Text.Trim();
            int seconds;
            if (int.TryParse(inGuardSeconds.Text.Trim(), out seconds)) o.Seconds = Math.Max(1, Math.Min(120, seconds));
            o.Action = GuardActions[Math.Max(0, pickGuardAction.SelectedIndex)];
            o.Allow = SplitGuardList(inGuardAllow.Text);
            o.Exclude = SplitGuardList(inGuardExclude.Text);
            o.Keywords = guardBook.Active();
        }

        private static List<string> SplitGuardList(string text)
        {
            List<string> list = new List<string>();
            foreach (string part in text.Split(new char[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.Trim().Length > 0) list.Add(part.Trim());
            }
            return list;
        }

        private void FillGuardCategories()
        {
            guardCatList.SuspendLayout();
            ClearList(guardCatList);
            int y = 0;
            foreach (string category in guardBook.Categories)
            {
                int count = guardBook.CountIn(category);
                if (count == 0) continue;
                ListRow row = new ListRow(true);
                row.Data = category;
                row.Title = L.T(category);
                row.SetDetail(count + L.T(" words"), ListRow.Plain);
                row.Checked = guardBook.CategoryOn[category];
                row.Toggled += OnGuardCategoryToggled;
                row.SetBounds(0, y, guardCatList.Width - SystemInformation.VerticalScrollBarWidth - 2, ListRow.RowHeight);
                row.ApplyTheme(theme);
                guardCatList.Controls.Add(row);
                y += ListRow.RowHeight;
            }
            guardCatList.ResumeLayout();
            lblGuardSource.Text = L.T("Untick a group to leave all its words out. Then tick or untick single words below.");
        }

        private void FillGuardWords()
        {
            if (guardBook == null) return;
            string search = GuardMatcher.Norm(inGuardSearch.Text);
            guardWordList.SuspendLayout();
            ClearList(guardWordList);
            int y = 0;
            foreach (GuardWord w in guardBook.Words)
            {
                bool on;
                if (!guardBook.CategoryOn.TryGetValue(w.Category, out on) || !on) continue;
                if (search.Length > 0 && GuardMatcher.Norm(w.Text).IndexOf(search, StringComparison.Ordinal) < 0 &&
                    w.Sources.IndexOf(inGuardSearch.Text.Trim(), StringComparison.OrdinalIgnoreCase) < 0) continue;
                ListRow row = new ListRow(true);
                row.Data = w;
                row.Title = w.Text;
                string from = w.Sources.Length > 0 ? w.Sources : L.T(w.Category);
                row.SetDetail(from, ListRow.Plain);
                row.Checked = w.On;
                row.Toggled += OnGuardWordToggled;
                row.KeyDown += OnGuardWordKeyDown;
                row.SetBounds(0, y, guardWordList.Width - SystemInformation.VerticalScrollBarWidth - 2, ListRow.RowHeight);
                row.ApplyTheme(theme);
                guardWordList.Controls.Add(row);
                y += ListRow.RowHeight;
            }
            guardWordList.ResumeLayout();
            ShowGuardCount();
        }

        private void ShowGuardCount()
        {
            lblGuardWords.Text = L.T("WORDS IN USE: ") + guardBook.Active().Count + L.T(" OF ") + guardBook.Words.Count;
            TestGuardTitle();
        }

        private void ShowGuardPicture()
        {
            if (picGuard.Image != null)
            {
                Image old = picGuard.Image;
                picGuard.Image = null;
                old.Dispose();
            }
            if (File.Exists(GuardConfig.ImagePath))
            {
                try
                {
                    using (FileStream stream = File.OpenRead(GuardConfig.ImagePath))
                    {
                        picGuard.Image = Image.FromStream(stream);
                    }
                    lblGuardPicture.Text = GuardConfig.ImageName;
                    return;
                }
                catch (Exception)
                {
                }
            }
            lblGuardPicture.Text = L.T("(no picture)");
        }

        private void ShowGuardSaved()
        {
            lblGuardSaved.Text = guardDirty
                ? L.T("Not saved yet. Press Save, then tick \"Browser guard\" on the Lockdown page and press Apply.")
                : L.T("Saved in LabLock-guard.txt. To send it to a PC: tick \"Browser guard\" on the Lockdown page and press Apply. Pause it from Veyon: LabLock.exe /guard-pause");
        }

        private void MarkGuardDirty()
        {
            if (guardFilling) return;
            guardDirty = true;
            ShowGuardSaved();
        }

        private void TestGuardTitle()
        {
            if (guardBook == null || lblGuardTest == null) return;
            GuardConfig probe = new GuardConfig();
            probe.Keywords = guardBook.Active();
            probe.Allow = SplitGuardList(inGuardAllow.Text);
            string found = new GuardMatcher(probe).Find(inGuardTest.Text);
            lblGuardTest.Text = found == null ? L.T("Not caught: the browser stays open.") : L.T("Caught by: ") + found;
            lblGuardTest.ForeColor = found == null ? theme.Subtle : theme.Warn;
        }

        // ------------------------------------------------------------------ events

        private void OnGuardChanged(object sender, EventArgs e)
        {
            MarkGuardDirty();
            if (sender == inGuardAllow) TestGuardTitle();
        }

        private void OnGuardCategoryToggled(object sender, EventArgs e)
        {
            ListRow row = (ListRow)sender;
            guardBook.CategoryOn[(string)row.Data] = row.Checked;
            MarkGuardDirty();
            FillGuardWords();
        }

        private void OnGuardWordToggled(object sender, EventArgs e)
        {
            ListRow row = (ListRow)sender;
            ((GuardWord)row.Data).On = row.Checked;
            MarkGuardDirty();
            ShowGuardCount();
        }

        /// <summary>Delete on a word of "My words" takes it out completely.</summary>
        private void OnGuardWordKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Delete) return;
            GuardWord w = (GuardWord)((ListRow)sender).Data;
            if (w.Category != GuardBook.MyWords) return;
            guardBook.Words.Remove(w);
            MarkGuardDirty();
            FillGuardCategories();
            FillGuardWords();
        }

        private void OnGuardNewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) OnGuardAddClick(sender, e);
        }

        private void OnGuardAddClick(object sender, EventArgs e)
        {
            string word = inGuardNew.Text.Trim();
            if (word.Length == 0) return;
            if (word.StartsWith("re:", StringComparison.Ordinal))
            {
                try
                {
                    new System.Text.RegularExpressions.Regex(word.Substring(3));
                }
                catch (ArgumentException)
                {
                    Tell("This regular expression is not valid.", MessageBoxIcon.Warning);
                    return;
                }
            }
            else if (GuardBook.Id(word).Length == 0)
            {
                Tell("A word needs at least one letter or digit.", MessageBoxIcon.Warning);
                return;
            }
            guardBook.AddCategory(GuardBook.MyWords, true);
            guardBook.CategoryOn[GuardBook.MyWords] = true;
            GuardWord existing = guardBook.Find(word);
            if (existing != null)
            {
                existing.On = true;
                guardBook.CategoryOn[existing.Category] = true;
            }
            else
            {
                guardBook.Add(word, GuardBook.MyWords, true, "");
            }
            inGuardNew.Text = "";
            MarkGuardDirty();
            FillGuardCategories();
            FillGuardWords();
        }

        private void OnGuardLoadClick(object sender, EventArgs e)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = L.T("Choose the Teleporter backup of the Pi-hole");
                dialog.Filter = L.T("Pi-hole Teleporter backup") + " (*.zip;*.db)|*.zip;*.db";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    Cursor = Cursors.WaitCursor;
                    List<PiholeRule> rules = Teleporter.Load(dialog.FileName);
                    int skipped;
                    int added = guardBook.Merge(rules, out skipped);
                    MarkGuardDirty();
                    FillGuardCategories();
                    FillGuardWords();
                    lblGuardSource.Text = Path.GetFileName(dialog.FileName) + ": " + rules.Count + L.T(" blocking rules, ") + added + L.T(" new words. Words already here keep their tick.");
                    WriteLog("Browser guard: " + rules.Count + " Pi-hole rules read, " + added + " new words.");
                }
                catch (Exception ex)
                {
                    Tell(L.T("The backup could not be read: ") + ex.Message, MessageBoxIcon.Warning);
                }
                finally
                {
                    Cursor = Cursors.Default;
                }
            }
        }

        private void OnGuardOpenFileClick(object sender, EventArgs e)
        {
            if (guardDirty && !SaveGuard()) return;
            if (!GuardConfig.EnsureFile())
            {
                Tell("LabLock-guard.txt could not be created next to LabLock.exe (is the USB stick write-protected?).", MessageBoxIcon.Warning);
                return;
            }
            try
            {
                Process.Start(Proc.SystemTool("notepad.exe"), "\"" + GuardConfig.FilePath + "\"");
                guardBook = null;   // read the file again the next time the page is shown
            }
            catch (Exception ex)
            {
                Tell("Notepad could not be started: " + ex.Message, MessageBoxIcon.Warning);
            }
        }

        private void OnGuardPictureClick(object sender, EventArgs e)
        {
            string file = BrowseForImage("Choose the picture shown above the guard's message");
            if (file == null) return;
            try
            {
                using (Image image = Image.FromFile(file))
                {
                    int width = Math.Min(720, image.Width);
                    int height = Math.Max(1, image.Height * width / Math.Max(1, image.Width));
                    using (Bitmap copy = new Bitmap(width, height))
                    {
                        using (Graphics g = Graphics.FromImage(copy))
                        {
                            g.Clear(Color.White);
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(image, 0, 0, width, height);
                        }
                        if (picGuard.Image != null)
                        {
                            Image old = picGuard.Image;
                            picGuard.Image = null;
                            old.Dispose();
                        }
                        copy.Save(GuardConfig.ImagePath, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                ShowGuardPicture();
                MarkGuardDirty();
            }
            catch (Exception ex)
            {
                Tell(L.T("The picture could not be saved: ") + ex.Message, MessageBoxIcon.Warning);
            }
        }

        private void OnGuardNoPictureClick(object sender, EventArgs e)
        {
            try
            {
                if (picGuard.Image != null)
                {
                    Image old = picGuard.Image;
                    picGuard.Image = null;
                    old.Dispose();
                }
                if (File.Exists(GuardConfig.ImagePath)) File.Delete(GuardConfig.ImagePath);
            }
            catch (Exception)
            {
            }
            ShowGuardPicture();
            MarkGuardDirty();
        }

        private void OnGuardPreviewClick(object sender, EventArgs e)
        {
            ReadGuardOptions();
            using (GuardNotice notice = new GuardNotice(guardBook.Options, "crazygames", GuardConfig.ImagePath, true))
            {
                notice.ShowDialog(this);
            }
        }

        private void OnGuardSaveClick(object sender, EventArgs e)
        {
            if (SaveGuard()) Tell("Saved. Now tick \"Browser guard\" on the Lockdown page and press Apply, on every PC (or with LabLock.exe /apply).", MessageBoxIcon.Information);
        }

        /// <summary>Writes LabLock-guard.txt. False when it could not be written.</summary>
        private bool SaveGuard()
        {
            if (guardBook == null) return true;
            ReadGuardOptions();
            if (guardBook.Options.Keywords.Count == 0)
            {
                Tell("No word is ticked, so the guard would never react. Tick some words first.", MessageBoxIcon.Warning);
                return false;
            }
            try
            {
                guardBook.Save(GuardConfig.FilePath);
            }
            catch (Exception ex)
            {
                Tell(L.T("LabLock-guard.txt could not be saved: ") + ex.Message, MessageBoxIcon.Warning);
                return false;
            }
            guardDirty = false;
            ShowGuardSaved();
            WriteLog("Browser guard saved: " + guardBook.Options.Keywords.Count + " words in use.");
            if (rows.Count > 0) RefreshStates();
            return true;
        }

        /// <summary>When the window closes with unsaved changes, they are saved (if there is a word to save).</summary>
        private void SaveGuardOnClose()
        {
            if (guardBook == null || !guardDirty) return;
            ReadGuardOptions();
            if (guardBook.Options.Keywords.Count == 0) return;
            try
            {
                guardBook.Save(GuardConfig.FilePath);
            }
            catch (Exception)
            {
            }
        }
    }
}
