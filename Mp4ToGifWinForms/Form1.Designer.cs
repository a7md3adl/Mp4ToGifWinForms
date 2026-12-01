namespace Mp4ToGifWinForms
{
    partial class Form1
    {
        /// <summary>
        ///  Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        ///  Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        ///  Required method for Designer support - do not modify
        ///  the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(Form1));
            label1 = new Label();
            label2 = new Label();
            label3 = new Label();
            label4 = new Label();
            _txtDestination = new TextBox();
            _txtSource = new TextBox();
            _cmbQuality = new ComboBox();
            _btnBrowseSource = new Button();
            _btnBrowseDest = new Button();
            _btnConvert = new Button();
            _progressBar = new ProgressBar();
            _lblStatus = new Label();
            VoiceLevel = new NumericUpDown();
            ((System.ComponentModel.ISupportInitialize)VoiceLevel).BeginInit();
            SuspendLayout();
            // 
            // label1
            // 
            label1.AutoSize = true;
            label1.Location = new Point(23, 27);
            label1.Name = "label1";
            label1.Size = new Size(46, 15);
            label1.TabIndex = 0;
            label1.Text = "Source:";
            // 
            // label2
            // 
            label2.AutoSize = true;
            label2.Location = new Point(23, 69);
            label2.Name = "label2";
            label2.Size = new Size(73, 15);
            label2.TabIndex = 1;
            label2.Text = "Destination: ";
            // 
            // label3
            // 
            label3.AutoSize = true;
            label3.Location = new Point(23, 107);
            label3.Name = "label3";
            label3.Size = new Size(84, 15);
            label3.TabIndex = 2;
            label3.Text = "Image Quality:";
            // 
            // label4
            // 
            label4.AutoSize = true;
            label4.Location = new Point(289, 106);
            label4.Name = "label4";
            label4.Size = new Size(72, 15);
            label4.TabIndex = 3;
            label4.Text = "Audio Level:";
            // 
            // _txtDestination
            // 
            _txtDestination.Location = new Point(112, 61);
            _txtDestination.Name = "_txtDestination";
            _txtDestination.Size = new Size(322, 23);
            _txtDestination.TabIndex = 4;
            // 
            // _txtSource
            // 
            _txtSource.Location = new Point(112, 24);
            _txtSource.Name = "_txtSource";
            _txtSource.Size = new Size(322, 23);
            _txtSource.TabIndex = 5;
            // 
            // _cmbQuality
            // 
            _cmbQuality.FormattingEnabled = true;
            _cmbQuality.Location = new Point(112, 103);
            _cmbQuality.Name = "_cmbQuality";
            _cmbQuality.Size = new Size(171, 23);
            _cmbQuality.TabIndex = 6;
            // 
            // _btnBrowseSource
            // 
            _btnBrowseSource.Location = new Point(447, 23);
            _btnBrowseSource.Name = "_btnBrowseSource";
            _btnBrowseSource.Size = new Size(75, 23);
            _btnBrowseSource.TabIndex = 8;
            _btnBrowseSource.Text = "Browse..";
            _btnBrowseSource.UseVisualStyleBackColor = true;
            // 
            // _btnBrowseDest
            // 
            _btnBrowseDest.Location = new Point(447, 61);
            _btnBrowseDest.Name = "_btnBrowseDest";
            _btnBrowseDest.Size = new Size(75, 23);
            _btnBrowseDest.TabIndex = 9;
            _btnBrowseDest.Text = "Save As..";
            _btnBrowseDest.UseVisualStyleBackColor = true;
            // 
            // _btnConvert
            // 
            _btnConvert.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
            _btnConvert.Location = new Point(447, 127);
            _btnConvert.Name = "_btnConvert";
            _btnConvert.Size = new Size(75, 55);
            _btnConvert.TabIndex = 10;
            _btnConvert.Text = "Convert";
            _btnConvert.UseVisualStyleBackColor = true;
            // 
            // _progressBar
            // 
            _progressBar.Location = new Point(23, 188);
            _progressBar.Name = "_progressBar";
            _progressBar.Size = new Size(499, 23);
            _progressBar.TabIndex = 11;
            // 
            // _lblStatus
            // 
            _lblStatus.AutoSize = true;
            _lblStatus.Location = new Point(23, 167);
            _lblStatus.Name = "_lblStatus";
            _lblStatus.Size = new Size(80, 15);
            _lblStatus.TabIndex = 12;
            _lblStatus.Text = "_Status Lable_";
            // 
            // VoiceLevel
            // 
            VoiceLevel.DecimalPlaces = 1;
            VoiceLevel.Increment = new decimal(new int[] { 5, 0, 0, 65536 });
            VoiceLevel.Location = new Point(367, 103);
            VoiceLevel.Maximum = new decimal(new int[] { 35, 0, 0, 65536 });
            VoiceLevel.Minimum = new decimal(new int[] { 15, 0, 0, 65536 });
            VoiceLevel.Name = "VoiceLevel";
            VoiceLevel.Size = new Size(63, 23);
            VoiceLevel.TabIndex = 13;
            VoiceLevel.Value = new decimal(new int[] { 15, 0, 0, 65536 });
            // 
            // Form1
            // 
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(544, 227);
            Controls.Add(VoiceLevel);
            Controls.Add(_lblStatus);
            Controls.Add(_progressBar);
            Controls.Add(_btnConvert);
            Controls.Add(_btnBrowseDest);
            Controls.Add(_btnBrowseSource);
            Controls.Add(_cmbQuality);
            Controls.Add(_txtSource);
            Controls.Add(_txtDestination);
            Controls.Add(label4);
            Controls.Add(label3);
            Controls.Add(label2);
            Controls.Add(label1);
            Icon = (Icon)resources.GetObject("$this.Icon");
            Name = "Form1";
            StartPosition = FormStartPosition.CenterScreen;
            Text = "MP4 to GIF Converter (FFmpeg)";
            ((System.ComponentModel.ISupportInitialize)VoiceLevel).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private Label label1;
        private Label label2;
        private Label label3;
        private Label label4;
        private TextBox _txtDestination;
        private TextBox _txtSource;
        private ComboBox _cmbQuality;
        private Button _btnBrowseSource;
        private Button _btnBrowseDest;
        private Button _btnConvert;
        private ProgressBar _progressBar;
        private Label _lblStatus;
        private NumericUpDown VoiceLevel;
    }
}
