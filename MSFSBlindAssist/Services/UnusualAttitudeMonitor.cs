using System;

namespace MSFSBlindAssist.Services;

/// <summary>
/// The alert for an attitude the pilot has not noticed (DA40S-13, which has the accident behind
/// it). Every other attitude channel has to be asked, or is a tone for a manoeuvre the pilot meant
/// to make, and a steep coordinated bank feels like sitting upright. It would seize a sighted
/// pilot's attention off the attitude indicator, so it interrupts.
///
/// ⚠️ It announces the recovery as well, a deliberate exception to the rule that a cleared fault
/// stays silent: "am I level yet?" is the question a pilot rolling out is asking.
/// </summary>
public static class UnusualAttitudeMonitor
{
    /// <summary>
    /// Beyond a normal manoeuvre. A rate-one turn is 15-25 degrees and a deliberate steep turn
    /// is 45, so 45 is the boundary between "flying" and "something has got away from you".
    /// </summary>
    public const double BankAlertDeg = 45;

    /// <summary>
    /// Hysteresis, so an aeroplane sitting on the threshold does not chatter. Recovery is
    /// called at 20 degrees rather than at wings level: a pilot rolling out wants to know they
    /// are back inside normal manoeuvring, not to be held to a millimetre.
    /// </summary>
    public const double BankClearDeg = 20;

    /// <summary>
    /// The pitch limits of the documented upset definition: FAA AC 120-111 (Upset Prevention and
    /// Recovery Training) calls an aeroplane upset beyond 25 degrees nose up or 10 degrees nose
    /// down (and 45 degrees of bank, <see cref="BankAlertDeg"/>).
    /// </summary>
    public const double PitchUpAlertDeg = 25;
    public const double PitchDownAlertDeg = -10;

    /// <summary>
    /// Hysteresis per direction, so an aeroplane sitting on a limit does not chatter: "Pitch
    /// normal" once the nose is back below 15 up and above 5 down. One shared band could not
    /// work with the AC's figures, because the nose-down limit (10) would sit ON a 10-degree
    /// clear band.
    /// </summary>
    public const double PitchUpClearDeg = 15;
    public const double PitchDownClearDeg = -5;

    /// <summary>How much worse it has to get before it is worth saying again.</summary>
    public const double WorseningStepDeg = 20;

    /// <summary>What one sample means once compared with what was last said.</summary>
    public readonly struct Verdict
    {
        /// <summary>What to say, or empty for silence.</summary>
        public string Message { get; init; }
        /// <summary>The state to carry into the next sample.</summary>
        public State Next { get; init; }
    }

    /// <summary>Carried between samples. Default is "nothing said, nothing wrong".</summary>
    public readonly struct State
    {
        public bool BankAlerted { get; init; }
        /// <summary>The bank last spoken, left-positive.</summary>
        public double BankSpokenDeg { get; init; }
        public bool PitchAlerted { get; init; }
        public double PitchSpokenDeg { get; init; }
    }

    /// <summary>
    /// The two attitude SimVars exactly as SimConnect delivers them. ⚠️ BANK IS LEFT-POSITIVE:
    /// <c>PLANE BANK DEGREES</c> reports a RIGHT bank as a NEGATIVE number, the opposite of every
    /// tone API in this codebase. ⚠️ PITCH IS NOSE-UP NEGATIVE (<c>PLANE PITCH DEGREES</c> is a
    /// body-axis angle, which is why hand fly negates it too). The naming is done here, once, so no
    /// call site has to remember it.
    /// </summary>
    public static Verdict EvaluateSim(double simBankDeg, double simPitchDeg, bool onGround, State state)
        => Evaluate(simBankDeg, -simPitchDeg, onGround, state);

    /// <summary>Pitch here is NOSE-UP POSITIVE; a caller holding the raw SimVar uses
    /// <see cref="EvaluateSim"/>.</summary>
    public static Verdict Evaluate(double bankDegLeftPositive, double pitchDeg,
                                   bool onGround, State state)
    {
        // On the ground an attitude reading is the scenery, not the aeroplane. A parked
        // aircraft on a slope must never be told it is in an unusual attitude.
        if (onGround) return new Verdict { Message = "", Next = default };

        double bankMagnitude = Math.Abs(bankDegLeftPositive);
        bool bankRight = bankDegLeftPositive < 0;

        // ---- bank, which is the one that kills ------------------------------------------
        if (bankMagnitude >= BankAlertDeg)
        {
            // The other side is a new upset whatever its size: the last thing said names a
            // direction, and it is now the wrong one.
            bool onset = !state.BankAlerted ||
                         Math.Sign(bankDegLeftPositive) != Math.Sign(state.BankSpokenDeg);
            bool worse = bankMagnitude >= Math.Abs(state.BankSpokenDeg) + WorseningStepDeg;

            if (onset || worse)
            {
                return new Verdict
                {
                    // The DIRECTION first, because it is the half that tells the pilot which
                    // way to move the stick, and the number second.
                    Message = $"Bank {(bankRight ? "right" : "left")} {bankMagnitude:0} degrees.",
                    Next = new State
                    {
                        BankAlerted = true,
                        BankSpokenDeg = bankDegLeftPositive,
                        PitchAlerted = state.PitchAlerted,
                        PitchSpokenDeg = state.PitchSpokenDeg
                    }
                };
            }
        }
        else if (state.BankAlerted && bankMagnitude <= BankClearDeg)
        {
            return new Verdict
            {
                Message = "Wings level.",
                Next = new State
                {
                    BankAlerted = false,
                    BankSpokenDeg = 0,
                    PitchAlerted = state.PitchAlerted,
                    PitchSpokenDeg = state.PitchSpokenDeg
                }
            };
        }

        // ---- pitch, checked second so a spiral reports the bank first --------------------
        bool pitchOut = pitchDeg >= PitchUpAlertDeg || pitchDeg <= PitchDownAlertDeg;
        if (pitchOut)
        {
            // A reversal is a new upset whatever its size: a stall break sampled at 1 Hz can go from
            // 27 up to 12 down without a sample in the clear band.
            bool reversed = state.PitchAlerted && Math.Sign(pitchDeg) != Math.Sign(state.PitchSpokenDeg);
            bool onset = !state.PitchAlerted || reversed;
            bool worse = state.PitchAlerted && !reversed &&
                         Math.Abs(pitchDeg) >= Math.Abs(state.PitchSpokenDeg) + WorseningStepDeg;

            if (onset || worse)
            {
                return new Verdict
                {
                    Message = $"Pitch {(pitchDeg > 0 ? "up" : "down")} {Math.Abs(pitchDeg):0} degrees.",
                    Next = new State
                    {
                        BankAlerted = state.BankAlerted,
                        BankSpokenDeg = state.BankSpokenDeg,
                        PitchAlerted = true,
                        PitchSpokenDeg = pitchDeg
                    }
                };
            }
        }
        else if (state.PitchAlerted && pitchDeg < PitchUpClearDeg && pitchDeg > PitchDownClearDeg)
        {
            return new Verdict
            {
                Message = "Pitch normal.",
                Next = new State
                {
                    BankAlerted = state.BankAlerted,
                    BankSpokenDeg = state.BankSpokenDeg,
                    PitchAlerted = false,
                    PitchSpokenDeg = 0
                }
            };
        }

        return new Verdict { Message = "", Next = state };
    }
}
