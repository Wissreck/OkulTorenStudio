#pragma once

#include "canvas/CanvasScene.hpp"

#include <QCheckBox>
#include <QComboBox>
#include <QDoubleSpinBox>
#include <QFontComboBox>
#include <QLabel>
#include <QListWidget>
#include <QPlainTextEdit>
#include <QPushButton>
#include <QSpinBox>
#include <QTabWidget>
#include <QWidget>

namespace OkulToren {

class InspectorWidget : public QWidget {
    Q_OBJECT
public:
    explicit InspectorWidget(CanvasScene* scene, bool showAnimationSection, QWidget* parent = nullptr);

    void refreshLayerList();

signals:
    void applyBackgroundToAllRequested(const BackgroundStyle& bg);

private slots:
    void onPrimarySelectionChanged(const CanvasElementData* elem);
    void applyChangesFromUi();
    void pickColorAndApply(int role); // 0=text, 1=fill1, 2=fill2, 3=stroke, 4=bg1, 5=bg2

private:
    void updateButtonColorSwatch(QPushButton* btn, const QColor& color);

    CanvasScene* m_scene = nullptr;
    bool m_showAnimations = true;
    bool m_updatingUi = false;
    QString m_boundElementId;

    QTabWidget* m_tabs = nullptr;
    QLabel* m_selectionHint = nullptr;
    QWidget* m_styleElementBox = nullptr;
    QWidget* m_layoutElementBox = nullptr;

    // Layer list
    QListWidget* m_layerList = nullptr;

    // Geometry & Visibility
    QDoubleSpinBox* m_spinX = nullptr;
    QDoubleSpinBox* m_spinY = nullptr;
    QDoubleSpinBox* m_spinW = nullptr;
    QDoubleSpinBox* m_spinH = nullptr;
    QDoubleSpinBox* m_spinRot = nullptr;
    QSpinBox* m_spinOpacity = nullptr;
    QCheckBox* m_chkLocked = nullptr;

    // Text
    QPlainTextEdit* m_txtContent = nullptr;
    QFontComboBox* m_fontCombo = nullptr;
    QDoubleSpinBox* m_spinFontSize = nullptr;
    QCheckBox* m_chkBold = nullptr;
    QCheckBox* m_chkItalic = nullptr;
    QCheckBox* m_chkUnderline = nullptr;
    QCheckBox* m_chkShadow = nullptr;
    QComboBox* m_comboAlign = nullptr;
    QPushButton* m_btnTextColor = nullptr;

    // Fill & Stroke
    QCheckBox* m_chkGradFill = nullptr;
    QPushButton* m_btnFill1 = nullptr;
    QPushButton* m_btnFill2 = nullptr;
    QPushButton* m_btnStrokeColor = nullptr;
    QDoubleSpinBox* m_spinStrokeWidth = nullptr;
    QDoubleSpinBox* m_spinCornerRadius = nullptr;

    // Table section
    QWidget* m_tableBox = nullptr;
    QPushButton* m_btnAddRow = nullptr;
    QPushButton* m_btnDelRow = nullptr;
    QPushButton* m_btnAddCol = nullptr;
    QPushButton* m_btnDelCol = nullptr;

    // Animation section
    QWidget* m_animBox = nullptr;
    QComboBox* m_comboAnimType = nullptr;
    QComboBox* m_comboAnimTrigger = nullptr;
    QSpinBox* m_spinAnimDuration = nullptr;

    // Page Background
    QComboBox* m_comboBgMode = nullptr;
    QPushButton* m_btnBg1 = nullptr;
    QPushButton* m_btnBg2 = nullptr;
    QPushButton* m_btnBgImage = nullptr;
};

} // namespace OkulToren
