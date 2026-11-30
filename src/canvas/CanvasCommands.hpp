#pragma once

#include "models/DocumentModels.hpp"

#include <QUndoCommand>
#include <QVector>

namespace OkulToren {

class CanvasScene;

class AddElementCommand : public QUndoCommand {
public:
    AddElementCommand(CanvasScene* scene, const CanvasElementData& element, const QString& label = QStringLiteral("Nesne Ekle"));
    void undo() override;
    void redo() override;

private:
    CanvasScene* m_scene = nullptr;
    CanvasElementData m_element;
};

class RemoveElementsCommand : public QUndoCommand {
public:
    RemoveElementsCommand(CanvasScene* scene, const QVector<CanvasElementData>& elements, const QString& label = QStringLiteral("Nesne Sil"));
    void undo() override;
    void redo() override;

private:
    CanvasScene* m_scene = nullptr;
    QVector<CanvasElementData> m_elements;
};

class ModifyElementCommand : public QUndoCommand {
public:
    ModifyElementCommand(CanvasScene* scene, const CanvasElementData& before, const CanvasElementData& after, const QString& label = QStringLiteral("Nesne Düzenle"));
    void undo() override;
    void redo() override;

private:
    CanvasScene* m_scene = nullptr;
    CanvasElementData m_before;
    CanvasElementData m_after;
};

class ReplaceElementListCommand : public QUndoCommand {
public:
    ReplaceElementListCommand(
        CanvasScene* scene,
        const QVector<CanvasElementData>& before,
        const QVector<CanvasElementData>& after,
        const QString& label = QStringLiteral("Grupla / Düzenle"));
    void undo() override;
    void redo() override;

private:
    CanvasScene* m_scene = nullptr;
    QVector<CanvasElementData> m_before;
    QVector<CanvasElementData> m_after;
};

class ChangeBackgroundCommand : public QUndoCommand {
public:
    ChangeBackgroundCommand(CanvasScene* scene, const BackgroundStyle& before, const BackgroundStyle& after);
    void undo() override;
    void redo() override;

private:
    CanvasScene* m_scene = nullptr;
    BackgroundStyle m_before;
    BackgroundStyle m_after;
};

} // namespace OkulToren
