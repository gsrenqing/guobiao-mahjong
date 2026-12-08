using System;
using System.IO;
using System.Windows.Forms;

namespace GuoBiaoMahjong
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
            {
                try
                {
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "运行错误.txt"),
                        e.Exception.ToString());
                }
                catch { }
                MessageBox.Show("程序运行出现异常，详细信息已写入「运行错误.txt」。", "三亚国标麻将");
            };
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
