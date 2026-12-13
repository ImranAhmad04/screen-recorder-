namespace SimpleRecorder.Models;

public enum RecordingState
{
    Idle,
    Recording,
    Paused,
    Stopping,
    Saving,
    Completed,
    Error
}
