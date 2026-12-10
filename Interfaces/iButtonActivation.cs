using Godot;
using System;
/// <summary>
/// Base class for anything a <see cref="Button"/> can trigger, such as a <see cref="Door"/>.
/// Assign a node of a derived type to a button's buttonLinksTo export to link them.
/// Derived classes must override both methods.
/// </summary>
public partial class iButtonActivation : Node2D
{
    /// <summary>Performs the object's action when its linked button is pressed.</summary>
    /// <returns>True if the activation was handled.</returns>
    /// <exception cref="NotImplementedException">Thrown if a derived class does not override this method.</exception>
    /// <example>Called by Button.Activate(): buttonLinksTo.Activate();</example>
    public virtual bool Activate()
    {
        throw new NotImplementedException();
    }
    /// <summary>Reserved for reporting the object's state back to its button. Nothing calls it yet.</summary>
    /// <returns>A status value defined by the derived class.</returns>
    /// <exception cref="NotImplementedException">Thrown if a derived class does not override this method.</exception>
    public virtual int feedback()
    {
        throw new NotImplementedException();
    }

}
