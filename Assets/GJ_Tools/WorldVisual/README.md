# Trigger 结界可视化

## 独立物理绳

`Runtime/PhysicsTether.cs` 使用独立的 `PhysicsScene` 模拟多段关节绳和末端刚体。主物理场景不会查询到这些绳段、挂件或代理碰撞体。工具接收位姿、尺寸、局部连接点与 Transform，不引用角色或武器业务类型。

- 构造时传入根部位姿、末端物体局部包围盒、局部连接点、自由绳长和直径。
- `AddCapsule`、`AddBox` 注册只读的动画/模型姿态来源，在独立场景建立碰撞代理，不给来源对象添加组件。
- `AddMesh(Renderer source)` 按实际网格建立非凸碰撞代理，保留枪身外形之间的空处，避免整模型包围盒把绳子向侧面挤开。支持普通网格和蒙皮网格；蒙皮骨骼相对姿态或混合形状变化时复用烘焙网格更新碰撞，宿主整体移动不重新烘焙。调用方保有来源资源，工具只销毁自己生成的烘焙网格。
- `Step` 在小步长中同步代理及根部，并模拟绳段和末端刚体的自由摆动、转动与接触。
- `GetNode`、`Body` 提供渲染位姿，`Reset` 用于瞬移复位，`Dispose` 停用并释放全部独立物理对象及场景。
- 调用方负责区分第一、第三人称来源，显隐及对象切换时释放重建。工具只碰撞显式注册的代理，不自动查询主场景地图。

`TriggerVeilVisual` 为已有 Trigger Collider 补充独立渲染层，不参与物理，也不会修改来源 Collider、Layer 或 Tag。

## 使用

1. 在带有 `BoxCollider`、竖直 `CapsuleCollider` 或 `SphereCollider` 的 Trigger 物体上添加 `TriggerVeilVisual`。
2. 在 Inspector 中确认“来源 Trigger”，点击“生成 / 刷新 VeilVisual”。
3. 工具会创建子物体 `VeilVisual`，并只添加 `MeshFilter + MeshRenderer`。
4. Collider 尺寸改变后再次点击刷新。运行时用 `SetVisible(bool)` 控制显示；Transform 尺寸被脚本改变后调用 `RefreshShaderBounds()`。

也可以右键 Collider 组件标题，选择“添加或刷新 Trigger 结界可视化”。

BoxCollider 使用保存到 `Assets/Resource/Effects/TriggerVeil/Meshes` 的无顶底方筒 Mesh；CapsuleCollider 和 SphereCollider 使用 Unity 内置基础 Mesh。默认材质保存在 `Assets/Resource/Effects/TriggerVeil/M_TriggerVeil.mat`。

## 绳子配置与稳定性

`Runtime/ElasticTetherSettings.cs` 保留长度、世界重力与瞬移距离的序列化配置。运行时统一使用 `PhysicsTether`，编辑态只摆放静态位姿。原弹簧求解器与曲线工具已移除。

短绳使用稳定的绳段惯量与质量比例，避免毫米绳段和偏心挂件在关节投影中持续注入能量。碰撞代理每帧采样一次，仅在尺寸发生变化时更新碰撞形状；子步只插值位姿。`Gravity` 可覆盖世界重力，`Step`、`Reset`、`Dispose` 的调用与隔离语义保持不变。

## 圆截面路径渲染

`Runtime/TubePathRenderer.cs` 将世界坐标路径渲染为有实体圆截面的管状 Mesh，默认截面十二边，使用平滑径向法线，两端封口。工具只添加 `MeshFilter + MeshRenderer`，不创建碰撞器，也不依赖弹性绳求解器或挂件业务。

- `SetPositions(Vector3[] worldPositions)` 更新世界路径；输入点保存在组件内，调用方可以立即复用原数组。
- `Width` 为世界直径，父级旋转与非均匀缩放不会改变截面直径；`RadialSegments` 可在三至三十二边间调整。
- `SharedMaterial` 使用已有材质，`Color` 通过属性块设置 `_BaseColor` 和 `_Color`，不会实例化材质。需要圆管侧面明暗时使用受光材质。
- `SetVisible(bool)` 只控制 `MeshRenderer`，不改变物体激活状态；组件禁用时隐藏，重新启用时恢复所请求的显隐状态。
- `PositionCount` 与 `GetPosition(int)` 返回原始输入点；重合点仅在生成网格时去除。全部点重合、路径不足两点或直径为零时不生成可见几何。
- `Mesh`、`MeshRenderer` 提供只读检查入口；`Clear()` 清除路径和几何。

网格使用平行输运截面减少路径扭转；接近完全折返的位置分段封口，避免退化切线。点、顶点、法线、UV 和索引缓冲复用，只有首次使用、路径增长超出容量或截面边数改变时扩容；缩短路径会移除旧顶点和索引。世界路径在宿主 Transform 改变时自动重新转换到局部坐标，法线按对应的矩阵变换。工具支持编辑模式预览，拥有并在销毁时释放生成的临时 Mesh。
