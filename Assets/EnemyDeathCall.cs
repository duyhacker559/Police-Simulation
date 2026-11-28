using UnityEngine;

public class EnemyDeathCall : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created

    [SerializeField] private Enemy enemy;
    void Start()
    {
        
    }

    public void Death()
    {
        if (enemy != null)
        {
            enemy.Dying();
        }
    }
}
