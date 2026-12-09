namespace CryptoDash.Application.Trading;
public sealed class DailyDigestOptions {
    public bool Enabled {get;set;}
    public decimal DailyBudgetUsd {get;set;}=.01m;
    public int OwnerUserId {get;set;}=1;
    public string Directory {get;set;}="reports/daily-digest";
    public string SharedBudgetConnectionString {get;set;}="";
    public string ApiKey {get;set;}="";
    public void Validate() {
        if(DailyBudgetUsd!=.01m || OwnerUserId!=1 || string.IsNullOrWhiteSpace(Directory) ||
           Enabled && (string.IsNullOrWhiteSpace(ApiKey) || string.IsNullOrWhiteSpace(SharedBudgetConnectionString)))
            throw new InvalidOperationException("Resumo diário exige proprietário, orçamento próprio US$ 0,01 e orçamento global existente; sem chave permanece desativado.");
    }
}
public static class DailyDigestPolicy {
    public static readonly Guid ExperimentId=Guid.Parse("b5fcf6ae-6573-4721-a670-94f19c95be54");
    public const long EnvelopeMicros=10000;
    public const int MaxOutput=192;
    public static bool WithinEnvelope(int countedInput)=>countedInput>0 && 2L*countedInput+5L*MaxOutput<=EnvelopeMicros;
}
