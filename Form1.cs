using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PowerSaveCS
{
    public partial class Form1 : Form
    {
        private InputMonitor _inputMonitor;
        private Timer _uiTimer;
        private bool moniting = false;
        private int noInputTimes = 0;

        private readonly int maxNoInputSeconds = 5 * 60; // 5分钟
        private readonly int singleLoopSeconds = 1;

        public Form1()
        {
            InitializeComponent();
            //this.Load += Form1_Load;
            this.FormClosing += Form1_FormClosing;
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            this.switchMonitingState();
        }

        private void UiTimer_Tick(object sender, EventArgs e)
        {
            // Example: 检查最近1秒内是否收到各类输入
            TimeSpan window = TimeSpan.FromSeconds(singleLoopSeconds);

            bool kb = _inputMonitor.HasKeyboardInputWithin(window);
            bool ms = _inputMonitor.HasMouseInputWithin(window);
            bool gp = _inputMonitor.HasGamepadInputWithin(window);

            // 这里把结果显示到窗口标题，实际请更新到你自己的 UI 控件
            this.Text = $"KB:{kb} MS:{ms} GP:{gp} (LastKB:{_inputMonitor.LastKeyboardInputUtc:HH:mm:ss.fff})";

            if (kb || ms || gp)
            {
                noInputTimes = 0;
                //return;
            }

            noInputTimes = noInputTimes + singleLoopSeconds;

            string log = string.Format("{0:HH:mm:ss.fff} 连续[{1}]秒没有输入, 距离休眠还有[{2}]秒",
               System.DateTime.Now, noInputTimes, maxNoInputSeconds - noInputTimes);

            if (this.textBox1.Lines.Length > 1000)
            {
                this.textBox1.Lines = this.textBox1.Lines.Skip(this.textBox1.Lines.Length - 800).ToArray();
            }

            this.textBox1.AppendText(log + Environment.NewLine);

            if (noInputTimes >= maxNoInputSeconds) // 连续5分钟没有输入
            {
                // 执行待机操作
                noInputTimes = 0;
                Process.Start("rundll32.exe", "powrprof.dll,SetSuspendState 0,1,0");
            }
        }

        private void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (this.moniting) 
            {
                this.switchMonitingState();
            }
        }

        private void button1_Click(object sender, EventArgs e)
        {
            switchMonitingState();
        }

        private void switchMonitingState()
        {
            if (!this.moniting)
            {
                noInputTimes = 0;

                _inputMonitor = new InputMonitor(gamepadPollIntervalMs: 1000 * singleLoopSeconds);
                _inputMonitor.Start();

                _uiTimer = new Timer();
                _uiTimer.Interval = 1000 * singleLoopSeconds;
                _uiTimer.Tick += UiTimer_Tick;
                _uiTimer.Start();

                this.button1.Text = "running...";

                moniting = true;
            }
            else
            {
                _uiTimer.Stop();
                _uiTimer.Dispose();
                _inputMonitor.Dispose();

                this.button1.Text = "stop...";

                moniting = false;
            }
        }
    }
}
