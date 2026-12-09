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

        private const long MaxKycFileSize = 15 * 1024 * 1024;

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

        // Send only the document being added or replaced; omitted multipart fields stay unchanged.
        public async Task<SwaggerResponse<KycUploadResponse>> KycUploadDocumentsAsync(
            IBrowserFile? registration,
            IBrowserFile? license,
            CancellationToken cancellationToken = default)
        {
            if (registration is null && license is null)
                throw new ArgumentException("Select a CAC or operating license file.");

            using var content = new MultipartFormDataContent();
            AddKycFile(content, registration, "Registration", cancellationToken);
            AddKycFile(content, license, "License", cancellationToken);

            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v5/sender-ids/kyc")
            {
                Content = content
            };
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            PrepareRequest(_httpClient, request, "api/v5/sender-ids/kyc");

            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            ProcessResponse(_httpClient, response);

            var headers = response.Headers.ToDictionary(header => header.Key, header => header.Value);
            if (response.Content?.Headers is { } contentHeaders)
            {
                foreach (var header in contentHeaders)
                    headers[header.Key] = header.Value;
            }

            var statusCode = (int)response.StatusCode;
            if (statusCode != (int)HttpStatusCode.OK)
            {
                var responseBody = response.Content is null
                    ? null
                    : await response.Content.ReadAsStringAsync(cancellationToken);
                throw new ApiException(
                    $"The HTTP status code of the response was not expected ({statusCode}).",
                    statusCode,
                    responseBody,
                    headers,
                    null);
            }

            var result = await ReadObjectResponseAsync<KycUploadResponse>(response, headers, cancellationToken);
            if (result.Object is null)
                throw new ApiException("The KYC upload response was empty.", statusCode, result.Text, headers, null);

            return new SwaggerResponse<KycUploadResponse>(statusCode, headers, result.Object);
        }

        private static void AddKycFile(
            MultipartFormDataContent content,
            IBrowserFile? file,
            string fieldName,
            CancellationToken cancellationToken)
        {
            if (file is null)
                return;

            var stream = file.OpenReadStream(MaxKycFileSize, cancellationToken);
            var fileContent = new StreamContent(stream);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            content.Add(fileContent, fieldName, file.Name);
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
                        return error?.Message ?? Response;
                    }
                    catch (Exception ex)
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
