namespace FinSight.Modules.Auth.Dtos;

// Id bilerek YOK: e-posta zaten kayıtlıysa gerçek id sızar, uydurma id ise gerçek id'lerden ayırt edilir. Gövde iki yolda da
// yalnızca isteğin kendi (normalize) e-postasını yansıtır, böylece e-postaya bağımlı bir bilgi taşımaz
public sealed record RegisterResponse(string Email);
