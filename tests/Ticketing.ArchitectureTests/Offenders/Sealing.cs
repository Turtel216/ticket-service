// Deliberate violations: the rule tests show that each rule finds these and passes the clean types.
namespace Ticketing.ArchitectureTests.Offenders.Sealing;

public class LeftUnsealed;

public record RecordLeftUnsealed(int Value);

public record BaseRecord(int Value);

public sealed record DerivedRecord(int Value, int Extra) : BaseRecord(Value);

public abstract class AbstractBase;

public sealed class SealedClass;

public interface ISomething;
