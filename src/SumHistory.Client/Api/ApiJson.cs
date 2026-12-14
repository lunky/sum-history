using System.Text.Json;
using System.Text.Json.Serialization;
using SumHistory.Contracts;

namespace SumHistory.Client.Api;

/// <summary>
/// JSON code generated at build time, which Refit 18 needs and which survives trimming.
/// Every type the API sends or receives must be listed here.
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ApiProblem))]
[JsonSerializable(typeof(SumResponse))]
[JsonSerializable(typeof(List<SumResponse>))]
[JsonSerializable(typeof(List<AdminSumResponse>))]
[JsonSerializable(typeof(UserResponse))]
[JsonSerializable(typeof(List<UserResponse>))]
[JsonSerializable(typeof(CreateUserRequest))]
[JsonSerializable(typeof(ChangeRoleRequest))]
[JsonSerializable(typeof(SetPasswordRequest))]
public sealed partial class ApiJson : JsonSerializerContext;
