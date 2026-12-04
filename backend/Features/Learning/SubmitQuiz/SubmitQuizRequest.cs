using System.Text.Json.Serialization;

namespace backend.Features.Learning.SubmitQuiz;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public class SubmitQuizRequest
{
    public List<SubmitQuizAnswerRequest?>? Answers { get; set; }
}
