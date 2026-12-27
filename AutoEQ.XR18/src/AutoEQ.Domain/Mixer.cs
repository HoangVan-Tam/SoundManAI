namespace AutoEQ.Domain;

public record Mixer(string Address, string Name, string Model, string Firmware);
public enum Capability { Identify, ObserveChanges, WriteEq, SetPhantom, Delay, Crossover }
