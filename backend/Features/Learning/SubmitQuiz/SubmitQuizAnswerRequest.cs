using System.Text.Json.Serialization;

namespace backend.Features.Learning.SubmitQuiz;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public class SubmitQuizAnswerRequest
{
    public int QuestionId { get; set; }
    public int SelectedOptionId { get; set; }
}
