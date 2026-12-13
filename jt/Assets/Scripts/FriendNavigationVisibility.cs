using UnityEngine;

public sealed class FriendNavigationVisibility : MonoBehaviour
{
    Transform navigation;
    bool restore;
    public void Bind(Transform target){navigation=target;Hide();}
    void OnEnable(){Hide();}
    void Hide(){if(navigation && navigation.gameObject.activeSelf){restore=true;navigation.gameObject.SetActive(false);}}
    void OnDisable(){if(restore && navigation)navigation.gameObject.SetActive(true);restore=false;}
}
