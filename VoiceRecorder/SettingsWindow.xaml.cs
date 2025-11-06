using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using NAudio.Wave;

namespace VoiceRecorder
{
    /// <summary>
    /// Interaction logic for SettingsWindow.xaml
    /// </summary>
    public partial class SettingsWindow : Window
    {
        private ObservableCollection<MicrophoneDevice> _devices = new ObservableCollection<MicrophoneDevice>();
        private ObservableCollection<SpeakerDevice> _speakers = new ObservableCollection<SpeakerDevice>();
        private WaveInEvent? _testRecorder;
        private DispatcherTimer? _volumeTimer;
        private int _selectedDeviceNumber = -1;
        private int _selectedOutputDeviceNumber = -1;

        // Properties for storing settings
        public int SelectedDeviceNumber => _selectedDeviceNumber;
        public int SelectedOutputDeviceNumber => _selectedOutputDeviceNumber;
        public int SampleRate { get; private set; } = 8000; // Bluetooth HFP phone quality
        public int BitsPerSample { get; private set; } = 16;
        public int Channels { get; private set; } = 1;
        public int BufferMilliseconds { get; private set; } = 100; // Bluetooth stability
        public bool AutoGain { get; private set; } = true;
        public bool NoiseGate { get; private set; } = false;

        public SettingsWindow(int deviceNumber, int outputDeviceNumber, int sampleRate, int bitsPerSample,
            int channels, int bufferMs, bool autoGain, bool noiseGate)
        {
            InitializeComponent();

            // Set current settings
            _selectedDeviceNumber = deviceNumber;
            _selectedOutputDeviceNumber = outputDeviceNumber;
            SampleRate = sampleRate;
            BitsPerSample = bitsPerSample;
            Channels = channels;
            BufferMilliseconds = bufferMs;
            AutoGain = autoGain;
            NoiseGate = noiseGate;

            LoadMicrophones();
            LoadSpeakers();
            InitializeEventHandlers();
            InitializeSettingsUI();
        }

        /// <summary>
        /// Initialize event handlers
        /// </summary>
        private void InitializeEventHandlers()
        {
            btnRefreshDevices.Click += BtnRefreshDevices_Click;
            btnRefreshSpeakers.Click += BtnRefreshSpeakers_Click;
            btnTestMicrophone.Click += BtnTestMicrophone_Click;
            btnSave.Click += BtnSave_Click;
            btnCancel.Click += BtnCancel_Click;
            lbMicrophones.SelectionChanged += LbMicrophones_SelectionChanged;
            lbSpeakers.SelectionChanged += LbSpeakers_SelectionChanged;
        }

        /// <summary>
        /// Load microphone list
        /// </summary>
        private void LoadMicrophones()
        {
            _devices.Clear();

            try
            {
                int deviceCount = WaveInEvent.DeviceCount;

                for (int i = 0; i < deviceCount; i++)
                {
                    var capabilities = WaveInEvent.GetCapabilities(i);
                    _devices.Add(new MicrophoneDevice
                    {
                        DeviceNumber = i,
                        ProductName = capabilities.ProductName,
                        Channels = capabilities.Channels
                    });
                }

                lbMicrophones.ItemsSource = _devices;
                txtDeviceCount.Text = $"({deviceCount} devices)";

                // Select device based on saved settings
                if (_selectedDeviceNumber >= 0 && _selectedDeviceNumber < _devices.Count)
                {
                    lbMicrophones.SelectedIndex = _selectedDeviceNumber;
                }
                else if (_devices.Count > 0)
                {
                    lbMicrophones.SelectedIndex = 0;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading microphone list.\n{ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Load speaker list
        /// </summary>
        private void LoadSpeakers()
        {
            _speakers.Clear();

            try
            {
                int deviceCount = WaveOut.DeviceCount;

                for (int i = 0; i < deviceCount; i++)
                {
                    var capabilities = WaveOut.GetCapabilities(i);
                    _speakers.Add(new SpeakerDevice
                    {
                        DeviceNumber = i,
                        ProductName = capabilities.ProductName,
                        Channels = capabilities.Channels
                    });
                }

                lbSpeakers.ItemsSource = _speakers;
                txtSpeakerCount.Text = $"({deviceCount} devices)";

                // Select device based on saved settings
                if (_selectedOutputDeviceNumber >= 0 && _selectedOutputDeviceNumber < _speakers.Count)
                {
                    lbSpeakers.SelectedIndex = _selectedOutputDeviceNumber;
                }
                else if (_speakers.Count > 0)
                {
                    lbSpeakers.SelectedIndex = 0;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading speaker list.\n{ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Initialize settings UI with current values
        /// </summary>
        private void InitializeSettingsUI()
        {
            // Set sample rate
            var sampleRateValues = new[] { 8000, 16000, 22050, 44100, 48000 };
            for (int i = 0; i < cbSampleRate.Items.Count; i++)
            {
                var item = cbSampleRate.Items[i] as System.Windows.Controls.ComboBoxItem;
                if (item?.Content.ToString()?.StartsWith(SampleRate.ToString()) == true)
                {
                    cbSampleRate.SelectedIndex = i;
                    break;
                }
            }

            // Set bit depth
            var bitDepthValues = new[] { 8, 16, 24, 32 };
            for (int i = 0; i < cbBitDepth.Items.Count; i++)
            {
                var item = cbBitDepth.Items[i] as System.Windows.Controls.ComboBoxItem;
                if (item?.Content.ToString()?.StartsWith(BitsPerSample.ToString()) == true)
                {
                    cbBitDepth.SelectedIndex = i;
                    break;
                }
            }

            // Set channels
            for (int i = 0; i < cbChannels.Items.Count; i++)
            {
                var item = cbChannels.Items[i] as System.Windows.Controls.ComboBoxItem;
                if (item?.Content.ToString()?.StartsWith(Channels.ToString()) == true)
                {
                    cbChannels.SelectedIndex = i;
                    break;
                }
            }

            // Set buffer size
            var bufferValues = new[] { 20, 30, 50, 100, 200 };
            for (int i = 0; i < cbBufferSize.Items.Count; i++)
            {
                var item = cbBufferSize.Items[i] as System.Windows.Controls.ComboBoxItem;
                if (item?.Content.ToString()?.StartsWith(BufferMilliseconds.ToString()) == true)
                {
                    cbBufferSize.SelectedIndex = i;
                    break;
                }
            }

            // Set checkboxes
            chkAutoGain.IsChecked = AutoGain;
            chkNoiseGate.IsChecked = NoiseGate;
        }

        /// <summary>
        /// Refresh button click handler
        /// </summary>
        private void BtnRefreshDevices_Click(object sender, RoutedEventArgs e)
        {
            StopMicrophoneTest();
            LoadMicrophones();
        }

        /// <summary>
        /// Refresh speakers button click handler
        /// </summary>
        private void BtnRefreshSpeakers_Click(object sender, RoutedEventArgs e)
        {
            LoadSpeakers();
        }

        /// <summary>
        /// Microphone selection changed handler
        /// </summary>
        private void LbMicrophones_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (lbMicrophones.SelectedItem is MicrophoneDevice device)
            {
                _selectedDeviceNumber = device.DeviceNumber;
                StopMicrophoneTest();
            }
        }

        /// <summary>
        /// Speaker selection changed handler
        /// </summary>
        private void LbSpeakers_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (lbSpeakers.SelectedItem is SpeakerDevice device)
            {
                _selectedOutputDeviceNumber = device.DeviceNumber;
            }
        }

        /// <summary>
        /// Test microphone button click handler
        /// </summary>
        private void BtnTestMicrophone_Click(object sender, RoutedEventArgs e)
        {
            if (_testRecorder != null)
            {
                StopMicrophoneTest();
                return;
            }

            if (_selectedDeviceNumber < 0)
            {
                MessageBox.Show("Please select a microphone first.", "Notice",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                _testRecorder = new WaveInEvent
                {
                    DeviceNumber = _selectedDeviceNumber,
                    WaveFormat = new WaveFormat(8000, 16, 1) // Bluetooth HFP phone quality
                };

                _testRecorder.DataAvailable += TestRecorder_DataAvailable;
                _testRecorder.StartRecording();

                // Show volume indicator UI
                volumeIndicatorBorder.Visibility = Visibility.Visible;
                btnTestMicrophone.Content = "⏹ Stop Test";

                // Start volume timer
                _volumeTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(100)
                };
                _volumeTimer.Start();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error testing microphone.\n{ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                StopMicrophoneTest();
            }
        }

        /// <summary>
        /// Microphone test data received handler
        /// </summary>
        private void TestRecorder_DataAvailable(object? sender, WaveInEventArgs e)
        {
            if (e.BytesRecorded == 0) return;

            // Calculate volume level (for 16-bit audio)
            float max = 0;
            for (int i = 0; i < e.BytesRecorded; i += 2)
            {
                short sample = BitConverter.ToInt16(e.Buffer, i);
                float sampleValue = Math.Abs(sample / 32768f);
                if (sampleValue > max) max = sampleValue;
            }

            // Update UI
            Dispatcher.Invoke(() =>
            {
                int volumePercent = (int)(max * 100);
                volumeProgressBar.Value = volumePercent;
                txtVolumeLevel.Text = $"{volumePercent}%";
            });
        }

        /// <summary>
        /// Stop microphone test
        /// </summary>
        private void StopMicrophoneTest()
        {
            if (_testRecorder != null)
            {
                _testRecorder.StopRecording();
                _testRecorder.DataAvailable -= TestRecorder_DataAvailable;
                _testRecorder.Dispose();
                _testRecorder = null;
            }

            _volumeTimer?.Stop();
            _volumeTimer = null;

            volumeIndicatorBorder.Visibility = Visibility.Collapsed;
            btnTestMicrophone.Content = "🎤 Test";
            volumeProgressBar.Value = 0;
            txtVolumeLevel.Text = "0%";
        }

        /// <summary>
        /// Save button click handler
        /// </summary>
        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedDeviceNumber < 0)
            {
                MessageBox.Show("Please select a microphone.", "Notice",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                // Parse sample rate
                var sampleRateText = (cbSampleRate.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content.ToString() ?? "";
                SampleRate = int.Parse(sampleRateText.Split(' ')[0]);

                // Parse bit depth
                var bitDepthText = (cbBitDepth.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content.ToString() ?? "";
                BitsPerSample = int.Parse(bitDepthText.Split(' ')[0]);

                // Parse channels
                var channelsText = (cbChannels.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content.ToString() ?? "";
                Channels = int.Parse(channelsText.Split(' ')[0]);

                // Parse buffer size
                var bufferText = (cbBufferSize.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content.ToString() ?? "";
                BufferMilliseconds = int.Parse(bufferText.Split(' ')[0]);

                // Checkbox values
                AutoGain = chkAutoGain.IsChecked ?? false;
                NoiseGate = chkNoiseGate.IsChecked ?? false;

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error saving settings.\n{ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Cancel button click handler
        /// </summary>
        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        /// <summary>
        /// Clean up resources when window is closing
        /// </summary>
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            StopMicrophoneTest();
            base.OnClosing(e);
        }
    }

    /// <summary>
    /// Microphone device information class
    /// </summary>
    public class MicrophoneDevice
    {
        public int DeviceNumber { get; set; }
        public string ProductName { get; set; } = string.Empty;
        public int Channels { get; set; }
    }

    /// <summary>
    /// Speaker device information class
    /// </summary>
    public class SpeakerDevice
    {
        public int DeviceNumber { get; set; }
        public string ProductName { get; set; } = string.Empty;
        public int Channels { get; set; }
    }
}
