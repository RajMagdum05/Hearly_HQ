namespace Hearly.App;

// Presentation lifecycle, independent of the background capture session and the future AI service.
internal enum QuestionUiState { Ready, Typing, Listening, Transcribing, Thinking, Responding, FollowUp, Error }
