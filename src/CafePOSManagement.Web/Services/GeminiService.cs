using System.Text;
using System.Text.Json;

namespace CafePOSManagement.Web.Services;

public class GeminiService
{
    private readonly IConfiguration _config;
    private readonly HttpClient _httpClient;
    // Dùng model Flash cho ổn định và free
    private readonly string _modelName = "gemini-3.5-flash-lite";
    private readonly string _endpoint = "https://generativelanguage.googleapis.com/v1beta/models/";

    public GeminiService(IConfiguration config, IHttpClientFactory httpClientFactory)
    {
        _config = config;
        _httpClient = httpClientFactory.CreateClient();
    }

    public async Task<string> GetAdviceAsync(string userMessage, string productListJson, string chatHistory = "")
    {
        string apiKey = _config["Gemini:ApiKey"] ?? "";
        if (string.IsNullOrEmpty(apiKey))
            return "Dạ, hiện tại em chưa được cấu hình để tư vấn. Anh/chị thông cảm ạ."; // Fallback nếu thiếu key

        // Nhồi danh sách món từ SQL vào prompt
        string prompt = $@"Bạn là trợ lý AI thân thiện của quán cafe PolyCafe. 
        Dưới đây là danh sách món trong quán (định dạng JSON):
        {productListJson}

        Lịch sử trò chuyện trước đó:
        {chatHistory}

        Khách hàng hỏi: '{userMessage}'

        Hãy trả lời tự nhiên, thân thiện bằng tiếng Việt. 
        Nếu khách hỏi món, hãy gợi ý 1-2 món phù hợp từ danh sách trên (kèm giá).
        Nếu khách hỏi 'còn món nào khác không' hay 'còn món nào khác mà cùng loại không' hay các câu hỏi đại loại vậy, hãy tìm món khác chưa từng xuất hiện, còn nếu không còn món nào phù hợp với loại đó, hãy trả lời thẳng thắn: 'Dạ, quán hiện chỉ có [số lượng] món [loại món] đó thôi ạ' và liệt kê lại chính xác số lượng đó.
        Nếu khách hỏi tính toán, hãy tính giúp, hoặc khách hỏi bất cứ thứ gì chủ đề khác, hãy trả lời giúp. 
        Nếu không biết, hãy nói khéo léo.
        TUYỆT ĐỐI KHÔNG ĐƯỢC LẶP LẠI câu hỏi của khách. Hãy trả lời đầy đủ ý, không được bỏ dở câu.
        Nếu khách hỏi tiếp về món đã nhắc trước đó, hãy nhớ lại ngữ cảnh trong lịch sử trò chuyện.";

        var requestBody = new
        {
            contents = new[]
            {
                new { parts = new[] { new { text = prompt } } }
            }
        };

        string url = $"{_endpoint}{_modelName}:generateContent?key={apiKey}";
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Content = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json");

        try
        {
            var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                string error = await response.Content.ReadAsStringAsync();
                // Nếu lỗi 429 (hết quota), trả về câu thông báo thân thiện
                if ((int)response.StatusCode == 429)
                    return "Dạ, em đang hơi quá tải một chút. Anh/chị đợi em vài giây rồi hỏi lại nhé!";
                Console.WriteLine("=== LỖI TỪ GEMINI ===");
                Console.WriteLine(error);
                return "Dạ, hiện tại em đang hơi quá tải do lượng truy cập lớn. Anh/chị vui lòng đợi 1-2 phút rồi thử lại giúp em nhé!";
            }

            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            var candidates = json.GetProperty("candidates");
            if (candidates.GetArrayLength() > 0)
            {
                var parts = candidates[0].GetProperty("content").GetProperty("parts");
                var fullText = new System.Text.StringBuilder();
                foreach (var part in parts.EnumerateArray())
                {
                    if (part.TryGetProperty("text", out var textProp))
                    {
                        fullText.Append(textProp.GetString());
                    }
                }
                return fullText.ToString() ?? "Dạ, em chưa nghĩ ra câu trả lời.";
            }
            return "Dạ, em chưa nghĩ ra câu trả lời.";
        }
        catch (Exception ex)
        {
            return $"Lỗi kết nối AI: {ex.Message}"; // Hiển thị lỗi ra ngoài để debug
        }
    }
}