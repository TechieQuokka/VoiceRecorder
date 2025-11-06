namespace VoiceRecorder
{
    /// <summary>
    /// Model class representing recording file information
    /// </summary>
    public class RecordingItem
    {
        /// <summary>
        /// File name
        /// </summary>
        public string FileName { get; set; } = string.Empty;

        /// <summary>
        /// Recording duration (formatted string, e.g., "00:05:23")
        /// </summary>
        public string Duration { get; set; } = string.Empty;

        /// <summary>
        /// File size (formatted string, e.g., "2.5 MB")
        /// </summary>
        public string FileSize { get; set; } = string.Empty;

        /// <summary>
        /// Creation date (formatted string)
        /// </summary>
        public string CreatedDate { get; set; } = string.Empty;

        /// <summary>
        /// Full file path
        /// </summary>
        public string FilePath { get; set; } = string.Empty;
    }
}
