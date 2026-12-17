using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using SMSLive247.Authentication;

namespace SMSLive247.OpenApi
{
    public partial class ApiClient
    {
        private readonly SmsAuthProvider? _authProvider;

        public ApiClient(HttpClient client, AuthenticationStateProvider authProvider) : this(client)
        {
            _authProvider = (SmsAuthProvider)authProvider;
        }

        partial void PrepareRequest(HttpClient client, HttpRequestMessage request, string url)
        {
            var apiKey = _authProvider?.GetApiKey();

            if (apiKey != null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.ToString());
        }

        partial void ProcessResponse(HttpClient client, HttpResponseMessage response)
        {
            if (response.StatusCode == HttpStatusCode.Created)
                response.StatusCode = HttpStatusCode.OK;
        }

    }

    public class SubAccountClient(HttpClient httpClient) : ApiClient(httpClient)
    {
        public SubAccountClient Impersonate(AccountResponse? account)
        {
            var apiKey = "fail-safely-by-sending-useless-api-key";
            try
            {
                apiKey = (new Guid(account!.Key!)).ToString();
            }
            finally
            {
                httpClient.DefaultRequestHeaders.Authorization
                    = new AuthenticationHeaderValue("Bearer", apiKey);
            }
            return this;
        }
    }

    public partial class AccountResponse
    {
        public string Initials => $"{FirstName?.Trim().FirstOrDefault()}{LastName?.Trim().FirstOrDefault()}";
        public string FullName => $"{FirstName} {LastName}";
    }

    public partial class FileParameter
    {
        // Keep the upload limit explicit; the browser file default is too small for KYC documents.
        public FileParameter(IBrowserFile file, long maxAllowedSize)
            : this(file.OpenReadStream(maxAllowedSize), file.Name, "application/pdf") { }

        public FileParameter(IBrowserFile file)
            : this(file.OpenReadStream(), file.Name, file.ContentType) { }

        public FileParameter(IBrowserFile file, string? filename)
            : this(file.OpenReadStream(), filename ?? file.Name, file.ContentType) { }
    }

    public partial class ApiException
    {
        public string FriendlyErrorMessage
        {
            get
            {
                if (Response != null)
                {
                    try
                    {
                        var error = JsonSerializer.Deserialize<ApiError>(Response);

                        // Validation responses sometimes put the useful explanation in `errors`,
                        // while the top-level message only says "Validation Failed".
                        if (error is { Message: "Validation Failed", Errors: { Length: > 0 } })
                        {
                            var detail = error.Errors
                                .Select(item => !string.IsNullOrWhiteSpace(item.Field)
                                    && !string.Equals(item.Field, "unknown", StringComparison.OrdinalIgnoreCase)
                                        ? item.Field
                                        : item.Message)
                                .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));

                            if (detail is not null)
                                return detail;
                        }

                        return error?.Message ?? Response;
                    }
                    catch (JsonException)
                    {
                        return Response;
                    }
                }
                else if (!string.IsNullOrEmpty(Message))
                {
                    return Message;
                }
                else
                {
                    return "An unknown API error occurred.";
                }
            }
        }

        public record class ApiError()
        {
            [JsonPropertyName("code")] public int Code { get; set; }
            [JsonPropertyName("message")] public string Message { get; set; } = "";
            [JsonPropertyName("errors")] public FieldError[]? Errors { get; set; }

            public class FieldError
            {
                [JsonPropertyName("field")] public string Field { get; set; } = "";
                [JsonPropertyName("message")] public string Message { get; set; } = "";
            }
        }
    }
}
