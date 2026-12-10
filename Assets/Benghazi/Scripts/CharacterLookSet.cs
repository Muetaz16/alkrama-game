using UnityEngine;

// What Tools > Character look > Set up leaves for the game (Resources/Look/CharacterLook.asset): the template material of
// the character skin (Materials/Templates/CharacterSkin_Template.mat) and the keyword sets a character's material may have
// and still be drawn with it - one material of the skin per set is kept in the build (Materials/Templates/Variants), so
// the build has the shader's variant for each.
public class CharacterLookSet : ScriptableObject
{
    public Material template;
    public string[] keywordSets = new string[0];
    public Material[] variants = new Material[0];
}
