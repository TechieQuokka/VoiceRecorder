using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using NAudio.Wave;

namespace VoiceRecorder
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        // Recording-related fields
        private WaveInEvent? _waveIn;
        private WaveFileWriter? _waveFileWriter;
        private Thread? _recordingThread;
        private volatile bool _isRecording = false;
        private string _currentRecordingPath = string.Empty;
        private DateTime _recordingStartTime;
        private DispatcherTimer _recordingTimer = new DispatcherTimer();
        private WaveOutEvent? _dummyWaveOut; // Dummy output for Bluetooth HFP activation

        // Playback-related fields
        private WaveOutEvent? _waveOut;
        private AudioFileReader? _audioFileReader;
        private DispatcherTimer _playbackTimer = new DispatcherTimer();

        // Settings-related fields
        private int _deviceNumber = 0;
        private int _outputDeviceNumber = -1; // -1 = default device
        private int _sampleRate = 8000; // Bluetooth HFP phone quality
        private int _bitsPerSample = 16;
        private int _channels = 1;
        private int _bufferMilliseconds = 100; // Increased for Bluetooth stability
        private bool _autoGain = true;
        private bool _noiseGate = false;

        // Recording file list
        private ObservableCollection<RecordingItem> _recordings = new ObservableCollection<RecordingItem>();
        private string _recordingsFolder = string.Empty;
        private string _settingsFilePath = string.Empty;

        public MainWindow()
        {
            InitializeComponent();
            InitializeRecordingsFolder();
            LoadSettings();
            InitializeEventHandlers();
            LoadRecordings();
            InitializeTimer();
        }

        /// <summary>
        /// Initialize recordings folder
        /// </summary>
        private void InitializeRecordingsFolder()
        {
            // Create Recordings folder in the executable's directory
            _recordingsFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Recordings");
            if (!Directory.Exists(_recordingsFolder))
            {
                Directory.CreateDirectory(_recordingsFolder);
            }

            // Set settings file path
            _settingsFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini");
        }

        /// <summary>
        /// Initialize event handlers
        /// </summary>
        private void InitializeEventHandlers()
        {
            btnRecord.Click += BtnRecord_Click;
            btnStop.Click += BtnStop_Click;
            btnSettings.Click += BtnSettings_Click;
            btnPlay.Click += BtnPlay_Click;
            btnPause.Click += BtnPause_Click;
            btnDelete.Click += BtnDelete_Click;
            btnOpenFolder.Click += BtnOpenFolder_Click;
            btnRefresh.Click += BtnRefresh_Click;
            lvRecordings.SelectionChanged += LvRecordings_SelectionChanged;
        }

        /// <summary>
        /// Initialize timer
        /// </summary>
        private void InitializeTimer()
        {
            _recordingTimer.Interval = TimeSpan.FromMilliseconds(100);
            _recordingTimer.Tick += RecordingTimer_Tick;

            _playbackTimer.Interval = TimeSpan.FromMilliseconds(100);
            _playbackTimer.Tick += PlaybackTimer_Tick;
        }

        /// <summary>
        /// Recording timer tick handler
        /// </summary>
        private void RecordingTimer_Tick(object? sender, EventArgs e)
        {
            if (_isRecording)
            {
                var elapsed = DateTime.Now - _recordingStartTime;
                txtRecordingTime.Text = elapsed.ToString(@"hh\:mm\:ss");
            }
        }

        /// <summary>
        /// Playback timer tick handler
        /// </summary>
        private void PlaybackTimer_Tick(object? sender, EventArgs e)
        {
            if (_audioFileReader != null && _waveOut != null)
            {
                var currentTime = _audioFileReader.CurrentTime;
                txtRecordingTime.Text = currentTime.ToString(@"hh\:mm\:ss");
            }
        }

        /// <summary>
        /// Record button click handler
        /// </summary>
        private void BtnRecord_Click(object sender, RoutedEventArgs e)
        {
            StartRecording();
        }

        /// <summary>
        /// Start recording
        /// </summary>
        private void StartRecording()
        {
            if (_isRecording) return;

            try
            {
                // Generate recording file path
                string fileName = $"Recording_{DateTime.Now:yyyyMMdd_HHmmss}.wav";
                _currentRecordingPath = Path.Combine(_recordingsFolder, fileName);

                // Create dummy output stream to activate Bluetooth HFP mode
                var silenceProvider = new NAudio.Wave.SilenceProvider(new WaveFormat(_sampleRate, _bitsPerSample, _channels));
                var bufferedSilence = new NAudio.Wave.BufferedWaveProvider(new WaveFormat(_sampleRate, _bitsPerSample, _channels))
                {
                    BufferLength = _sampleRate * _bitsPerSample / 8 * _channels, // 1 second buffer
                    DiscardOnBufferOverflow = true
                };

                // Fill with silence
                byte[] silenceBuffer = new byte[_sampleRate * _bitsPerSample / 8 * _channels / 10]; // 100ms of silence
                bufferedSilence.AddSamples(silenceBuffer, 0, silenceBuffer.Length);

                _dummyWaveOut = new WaveOutEvent();
                _dummyWaveOut.Init(bufferedSilence);
                _dummyWaveOut.Play();

                // Wait for Bluetooth profile switch (HFP activation)
                Thread.Sleep(200);

                // Initialize WaveIn
                _waveIn = new WaveInEvent
                {
                    DeviceNumber = _deviceNumber,
                    WaveFormat = new WaveFormat(_sampleRate, _bitsPerSample, _channels),
                    BufferMilliseconds = _bufferMilliseconds
                };

                // Initialize WaveFileWriter
                _waveFileWriter = new WaveFileWriter(_currentRecordingPath, _waveIn.WaveFormat);

                // Start recording
                _isRecording = true;
                _recordingStartTime = DateTime.Now;

                // Handle recording in thread
                _recordingThread = new Thread(RecordingThreadProc)
                {
                    IsBackground = true,
                    Name = "Recording Thread"
                };

                _waveIn.DataAvailable += WaveIn_DataAvailable;
                _waveIn.RecordingStopped += WaveIn_RecordingStopped;

                _recordingThread.Start();

                // Update UI
                Dispatcher.Invoke(() =>
                {
                    btnRecord.IsEnabled = false;
                    btnStop.IsEnabled = true;
                    btnSettings.IsEnabled = false;
                    txtStatus.Text = "Recording...";
                    txtRecordingTime.Text = "00:00:00";
                    _recordingTimer.Start();
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to start recording.\n{ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                StopRecording();
            }
        }

        /// <summary>
        /// Recording thread procedure
        /// </summary>
        private void RecordingThreadProc()
        {
            try
            {
                _waveIn?.StartRecording();

                // Wait until recording finishes
                while (_isRecording)
                {
                    Thread.Sleep(100);
                }
            }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() =>
                {
                    MessageBox.Show($"Error occurred during recording.\n{ex.Message}",
                        "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                });
            }
        }

        /// <summary>
        /// Recording data received handler
        /// </summary>
        private void WaveIn_DataAvailable(object? sender, WaveInEventArgs e)
        {
            if (_waveFileWriter != null && e.BytesRecorded > 0)
            {
                // Apply noise gate (optional)
                if (_noiseGate)
                {
                    ApplyNoiseGate(e.Buffer, e.BytesRecorded);
                }

                // Apply auto gain (optional)
                if (_autoGain)
                {
                    ApplyAutoGain(e.Buffer, e.BytesRecorded);
                }

                _waveFileWriter.Write(e.Buffer, 0, e.BytesRecorded);
            }
        }

        /// <summary>
        /// Recording stopped event handler
        /// </summary>
        private void WaveIn_RecordingStopped(object? sender, StoppedEventArgs e)
        {
            // Resource cleanup is handled in StopRecording
        }

        /// <summary>
        /// Stop button click handler
        /// </summary>
        private void BtnStop_Click(object sender, RoutedEventArgs e)
        {
            StopRecording();
        }

        /// <summary>
        /// Stop recording
        /// </summary>
        private void StopRecording()
        {
            if (!_isRecording) return;

            _isRecording = false;
            _recordingTimer.Stop();

            // Stop recording
            _waveIn?.StopRecording();

            // Wait for thread to finish
            if (_recordingThread != null && _recordingThread.IsAlive)
            {
                _recordingThread.Join(1000);
            }

            // Clean up resources
            if (_waveFileWriter != null)
            {
                _waveFileWriter.Flush(); // Ensure all buffered data is written
                _waveFileWriter.Dispose();
                _waveFileWriter = null;
            }

            if (_waveIn != null)
            {
                _waveIn.DataAvailable -= WaveIn_DataAvailable;
                _waveIn.RecordingStopped -= WaveIn_RecordingStopped;
                _waveIn.Dispose();
                _waveIn = null;
            }

            // Clean up dummy output stream
            if (_dummyWaveOut != null)
            {
                _dummyWaveOut.Stop();
                _dummyWaveOut.Dispose();
                _dummyWaveOut = null;
            }

            // Update UI
            Dispatcher.Invoke(() =>
            {
                btnRecord.IsEnabled = true;
                btnStop.IsEnabled = false;
                btnSettings.IsEnabled = true;
                txtStatus.Text = "Standby";
                txtRecordingTime.Text = "00:00:00";

                // Refresh recording list
                LoadRecordings();
            });
        }

        /// <summary>
        /// Apply noise gate
        /// </summary>
        private void ApplyNoiseGate(byte[] buffer, int bytesRecorded)
        {
            const float threshold = 0.02f; // Noise gate threshold

            for (int i = 0; i < bytesRecorded; i += 2)
            {
                short sample = BitConverter.ToInt16(buffer, i);
                float sampleValue = Math.Abs(sample / 32768f);

                if (sampleValue < threshold)
                {
                    // Set sounds below threshold to 0
                    buffer[i] = 0;
                    buffer[i + 1] = 0;
                }
            }
        }

        /// <summary>
        /// Apply auto gain (simple normalization)
        /// </summary>
        private void ApplyAutoGain(byte[] buffer, int bytesRecorded)
        {
            // Find maximum value
            float max = 0;
            for (int i = 0; i < bytesRecorded; i += 2)
            {
                short sample = BitConverter.ToInt16(buffer, i);
                float sampleValue = Math.Abs(sample / 32768f);
                if (sampleValue > max) max = sampleValue;
            }

            // Calculate gain (amplify if maximum is too low)
            // Increased target from 0.7f to 0.8f and max gain from 2.0f to 8.0f for Bluetooth microphones
            if (max > 0.01f && max < 0.7f) // Ignore very quiet noise (< 1%)
            {
                float gain = Math.Min(0.8f / max, 8.0f); // Amplify up to 8x maximum for low Bluetooth input

                for (int i = 0; i < bytesRecorded; i += 2)
                {
                    short sample = BitConverter.ToInt16(buffer, i);
                    short amplified = (short)Math.Max(Math.Min(sample * gain, short.MaxValue), short.MinValue);
                    byte[] amplifiedBytes = BitConverter.GetBytes(amplified);
                    buffer[i] = amplifiedBytes[0];
                    buffer[i + 1] = amplifiedBytes[1];
                }
            }
        }

        /// <summary>
        /// Settings button click handler
        /// </summary>
        private void BtnSettings_Click(object sender, RoutedEventArgs e)
        {
            var settingsWindow = new SettingsWindow(_deviceNumber, _outputDeviceNumber, _sampleRate, _bitsPerSample,
                _channels, _bufferMilliseconds, _autoGain, _noiseGate)
            {
                Owner = this
            };

            if (settingsWindow.ShowDialog() == true)
            {
                // Save settings
                _deviceNumber = settingsWindow.SelectedDeviceNumber;
                _outputDeviceNumber = settingsWindow.SelectedOutputDeviceNumber;
                _sampleRate = settingsWindow.SampleRate;
                _bitsPerSample = settingsWindow.BitsPerSample;
                _channels = settingsWindow.Channels;
                _bufferMilliseconds = settingsWindow.BufferMilliseconds;
                _autoGain = settingsWindow.AutoGain;
                _noiseGate = settingsWindow.NoiseGate;

                // Save to .ini file
                SaveSettings();

                MessageBox.Show("Settings saved.", "Notice",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        /// <summary>
        /// Load recording file list
        /// </summary>
        private void LoadRecordings()
        {
            _recordings.Clear();

            try
            {
                var files = Directory.GetFiles(_recordingsFolder, "*.wav")
                    .OrderByDescending(f => File.GetCreationTime(f));

                foreach (var file in files)
                {
                    var fileInfo = new FileInfo(file);
                    var duration = GetAudioDuration(file);

                    _recordings.Add(new RecordingItem
                    {
                        FileName = Path.GetFileName(file),
                        Duration = duration,
                        FileSize = FormatFileSize(fileInfo.Length),
                        CreatedDate = fileInfo.CreationTime.ToString("yyyy-MM-dd HH:mm:ss"),
                        FilePath = file
                    });
                }

                lvRecordings.ItemsSource = _recordings;
                txtFileCount.Text = $"({_recordings.Count} files)";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading recording file list.\n{ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Get audio file duration
        /// </summary>
        private string GetAudioDuration(string filePath)
        {
            try
            {
                using var reader = new AudioFileReader(filePath);
                return reader.TotalTime.ToString(@"hh\:mm\:ss");
            }
            catch
            {
                return "00:00:00";
            }
        }

        /// <summary>
        /// Format file size
        /// </summary>
        private string FormatFileSize(long bytes)
        {
            string[] sizes = { "B", "KB", "MB", "GB" };
            double len = bytes;
            int order = 0;

            while (len >= 1024 && order < sizes.Length - 1)
            {
                order++;
                len /= 1024;
            }

            return $"{len:0.##} {sizes[order]}";
        }

        /// <summary>
        /// Recording selection changed handler
        /// </summary>
        private void LvRecordings_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            bool hasSelection = lvRecordings.SelectedItem != null;
            btnPlay.IsEnabled = hasSelection;
            btnDelete.IsEnabled = hasSelection;

            if (!hasSelection)
            {
                StopPlayback();
            }
        }

        /// <summary>
        /// Play button click handler
        /// </summary>
        private void BtnPlay_Click(object sender, RoutedEventArgs e)
        {
            if (lvRecordings.SelectedItem is not RecordingItem recording) return;

            try
            {
                if (_waveOut != null && _waveOut.PlaybackState == PlaybackState.Playing)
                {
                    _waveOut.Pause();
                    _playbackTimer.Stop();
                    btnPlay.Content = "▶ Play";
                    btnPause.IsEnabled = false;
                    return;
                }

                if (_waveOut != null && _waveOut.PlaybackState == PlaybackState.Paused)
                {
                    _waveOut.Play();
                    _playbackTimer.Start();
                    btnPlay.Content = "⏸ Pause";
                    btnPause.IsEnabled = true;
                    return;
                }

                // Start new playback
                StopPlayback();

                _audioFileReader = new AudioFileReader(recording.FilePath);

                // 30x volume amplification
                var volumeProvider = new NAudio.Wave.SampleProviders.VolumeSampleProvider(_audioFileReader);
                volumeProvider.Volume = 30.0f;

                _waveOut = new WaveOutEvent();

                // Set output device if specified
                if (_outputDeviceNumber >= 0)
                {
                    _waveOut.DeviceNumber = _outputDeviceNumber;
                }

                _waveOut.Init(volumeProvider);
                _waveOut.PlaybackStopped += WaveOut_PlaybackStopped;
                _waveOut.Play();

                _playbackTimer.Start();
                btnPlay.Content = "⏸ Pause";
                btnPause.IsEnabled = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error during playback.\n{ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                StopPlayback();
            }
        }

        /// <summary>
        /// Pause button click handler
        /// </summary>
        private void BtnPause_Click(object sender, RoutedEventArgs e)
        {
            if (_waveOut?.PlaybackState == PlaybackState.Playing)
            {
                _waveOut.Pause();
                _playbackTimer.Stop();
                btnPlay.Content = "▶ Play";
                btnPause.IsEnabled = false;
            }
        }

        /// <summary>
        /// Playback finished event handler
        /// </summary>
        private void WaveOut_PlaybackStopped(object? sender, StoppedEventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                _playbackTimer.Stop();
                txtRecordingTime.Text = "00:00:00";
                btnPlay.Content = "▶ Play";
                btnPause.IsEnabled = false;
            });
        }

        /// <summary>
        /// Stop playback
        /// </summary>
        private void StopPlayback()
        {
            _playbackTimer.Stop();

            _waveOut?.Stop();
            _waveOut?.Dispose();
            _waveOut = null;

            _audioFileReader?.Dispose();
            _audioFileReader = null;

            txtRecordingTime.Text = "00:00:00";
            btnPlay.Content = "▶ Play";
            btnPause.IsEnabled = false;
        }

        /// <summary>
        /// Delete button click handler
        /// </summary>
        private void BtnDelete_Click(object sender, RoutedEventArgs e)
        {
            if (lvRecordings.SelectedItem is not RecordingItem recording) return;

            var result = MessageBox.Show($"Do you want to delete '{recording.FileName}'?",
                "Delete Confirmation", MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    StopPlayback();
                    File.Delete(recording.FilePath);
                    LoadRecordings();

                    MessageBox.Show("File deleted.", "Notice",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error deleting file.\n{ex.Message}",
                        "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        /// <summary>
        /// Open folder button click handler
        /// </summary>
        private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start("explorer.exe", _recordingsFolder);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to open folder.\n{ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Refresh button click handler
        /// </summary>
        private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        {
            LoadRecordings();
        }

        /// <summary>
        /// Clean up resources when window is closing
        /// </summary>
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (_isRecording)
            {
                var result = MessageBox.Show("Recording is in progress. Do you want to exit?",
                    "Exit Confirmation", MessageBoxButton.YesNo, MessageBoxImage.Question);

                if (result == MessageBoxResult.No)
                {
                    e.Cancel = true;
                    return;
                }

                StopRecording();
            }

            StopPlayback();
            _recordingTimer.Stop();

            base.OnClosing(e);
        }

        /// <summary>
        /// Save settings to .ini file
        /// </summary>
        private void SaveSettings()
        {
            try
            {
                var settings = new System.Text.StringBuilder();
                settings.AppendLine("[Audio]");
                settings.AppendLine($"DeviceNumber={_deviceNumber}");
                settings.AppendLine($"OutputDeviceNumber={_outputDeviceNumber}");
                settings.AppendLine($"SampleRate={_sampleRate}");
                settings.AppendLine($"BitsPerSample={_bitsPerSample}");
                settings.AppendLine($"Channels={_channels}");
                settings.AppendLine($"BufferMilliseconds={_bufferMilliseconds}");
                settings.AppendLine();
                settings.AppendLine("[Processing]");
                settings.AppendLine($"AutoGain={_autoGain}");
                settings.AppendLine($"NoiseGate={_noiseGate}");

                File.WriteAllText(_settingsFilePath, settings.ToString());
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error saving settings.\n{ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// Load settings from .ini file
        /// </summary>
        private void LoadSettings()
        {
            try
            {
                if (!File.Exists(_settingsFilePath))
                {
                    // Create default settings file
                    SaveSettings();
                    return;
                }

                var lines = File.ReadAllLines(_settingsFilePath);
                foreach (var line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line) || line.StartsWith("[")) continue;

                    var parts = line.Split('=');
                    if (parts.Length != 2) continue;

                    var key = parts[0].Trim();
                    var value = parts[1].Trim();

                    switch (key)
                    {
                        case "DeviceNumber":
                            if (int.TryParse(value, out int deviceNum))
                                _deviceNumber = deviceNum;
                            break;
                        case "OutputDeviceNumber":
                            if (int.TryParse(value, out int outputDeviceNum))
                                _outputDeviceNumber = outputDeviceNum;
                            break;
                        case "SampleRate":
                            if (int.TryParse(value, out int sampleRate))
                                _sampleRate = sampleRate;
                            break;
                        case "BitsPerSample":
                            if (int.TryParse(value, out int bitsPerSample))
                                _bitsPerSample = bitsPerSample;
                            break;
                        case "Channels":
                            if (int.TryParse(value, out int channels))
                                _channels = channels;
                            break;
                        case "BufferMilliseconds":
                            if (int.TryParse(value, out int bufferMs))
                                _bufferMilliseconds = bufferMs;
                            break;
                        case "AutoGain":
                            if (bool.TryParse(value, out bool autoGain))
                                _autoGain = autoGain;
                            break;
                        case "NoiseGate":
                            if (bool.TryParse(value, out bool noiseGate))
                                _noiseGate = noiseGate;
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading settings.\n{ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
