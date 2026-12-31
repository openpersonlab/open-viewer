using System;
using System.Windows.Forms;

namespace OpenViewer
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            FileAssocHelper.RefreshRegisteredPathIfNeeded(Application.ExecutablePath);

            string initialPath = null;
            if (args != null && args.Length > 0)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    if (!string.IsNullOrWhiteSpace(a) && !a.StartsWith("-"))
                    {
                        initialPath = a;
                        break;
                    }
                }
            }

            using (MainForm form = new MainForm(initialPath))
            {
                Application.Run(form);
            }
        }
    }
}
