// Magica Cloth 2.
// Copyright (c) 2023 MagicaSoft.
// https://magicasoft.jp
using System.Collections.Generic;
using UnityEngine;

namespace MagicaCloth2
{
    [System.Serializable]
    public class ClothSerializeData2 : IDataValidate, IValid, ITransform
    {
        [SerializeField]
        public ClothInitSerializeData initData = new ClothInitSerializeData();

        [SerializeField]
        public SelectionData selectionData = new SelectionData();

        [System.NonSerialized]
        public Dictionary<Transform, VertexAttribute> boneAttributeDict = new Dictionary<Transform, VertexAttribute>();

        [System.NonSerialized]
        public List<VertexAttribute[]> vertexAttributeList = new List<VertexAttribute[]>();

        public PreBuildSerializeData preBuildData = new PreBuildSerializeData();

        public ClothSerializeData2()
        {
        }

        public bool IsValid()
        {
            return true;
        }

        public void DataValidate()
        {
        }

        public override int GetHashCode()
        {
            int hash = 0;
            return hash;
        }

        public void GetUsedTransform(HashSet<Transform> transformSet)
        {
            initData.GetUsedTransform(transformSet);
            preBuildData.GetUsedTransform(transformSet);
        }

        public void ReplaceTransform(Dictionary<int, Transform> replaceDict)
        {
            initData.ReplaceTransform(replaceDict);
            preBuildData.ReplaceTransform(replaceDict);
        }
    }
}
